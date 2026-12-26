// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace ContextIndex.IntegrationTests.Audit;

/// <summary>
/// The audit coverage guard: every state-changing HTTP endpoint (every POST, PUT, PATCH and DELETE of the running application, including
/// endpoints added later), every MCP tool and every CLI command is audited or on an explicit allow-list with its reason; every action written
/// anywhere in the code is in the catalog (<see cref="AuditActions"/>), and docs/SECURITY.md lists the catalog.
/// </summary>
public sealed class AuditGuardTests(AuditGuardTests.Fixture fixture) : IClassFixture<AuditGuardTests.Fixture>
{
    public sealed class Fixture : WebTestFactory;

    private static readonly string[] MutatingMethods = [HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete];

    /// <summary>State-changing routes that are not audited by the endpoint guard, each with the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> EndpointAllowList = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["POST /api/v1/chat/conversations/{id:guid}/viewed"] =
            "Marks the caller's own conversation as read: an unread marker of the user interface, no data or permission changes.",
        ["POST /api/v1/admin/project-embeddings/preview"] = "Read-only preview of an embedding change (applying it is audited as project.embedding-*).",
        ["POST /api/v1/admin/chat/downloads/resolve"] = "Read-only: resolves a model reference to commit, size and license (the download is audited).",
        ["POST /api/v1/manage/projects/{projectId}/storage/check"] = "Read-only connection check of the project's database.",
        ["POST /api/v1/manage/projects/{projectId}/storage/plan"] = "Read-only plan of a storage change (starting the change is audited).",
        ["GET, POST /connect/authorize"] =
            "OAuth protocol endpoint: the handler audits every outcome itself (oauth.consent-granted, oauth.consent-denied, oauth.code-issued).",
        ["POST /connect/token"] = "OAuth protocol endpoint: the token handlers audit oauth.token-issued and oauth.token-rejected.",
        ["POST /connect/revoke"] = "Placeholder answering 400; revocation is handled by the OAuth server and audited as oauth.token-revoked.",
        ["POST /connect/register"] = "Dynamic client registration: the service audits oauth.client-registered.",
        ["POST /mcp/"] = "MCP transport (JSON-RPC over POST): every tool is read-only (Mcp_tools_are_read_only).",
        ["POST /api/agent/v1/hello"] =
            "The client agent's handshake (heartbeat): records the last-seen time and agent version; a token rotation it starts is audited as agent.token-rotated " +
            "when the agent confirms it, a reused superseded token as agent.token-reuse-detected.",
        ["POST /api/agent/v1/connect"] =
            "Starts a browser connect request of a client agent: nothing is granted until a signed-in user approves it (audited as agent.connect-approved " +
            "or agent.connect-denied); limited per address like enrollment.",
        ["POST /api/agent/v1/connect/poll"] =
            "The client agent polls its browser connect request: the delivery of the device token is audited as agent.device-enrolled (via browser), a refusal " +
            "as agent.enrollment-failed; the waiting answers change nothing but the poll interval.",
        ["DELETE /mcp/"] = "Closes an ephemeral SDK transport session. No application data changes.",
        ["POST /account/passkeys/sign-in/options"] =
            "Starts a passkey ceremony: a challenge in memory for 5 minutes, nothing stored; the response endpoint audits login.succeeded or login.failed.",
        ["POST /account/passkeys/two-factor/options"] =
            "Starts a passkey ceremony of the second step (a challenge in memory, nothing stored); the response endpoint audits the outcome.",
        ["POST /account/passkeys/register/options"] =
            "Starts adding a passkey (a challenge in memory, nothing stored; a password confirmation is audited as user.reauthenticated or user.reauthentication-failed); " +
            "the response endpoint audits user.sign-in-method-added or user.sign-in-method-add-failed.",
        ["POST /account/setup/usage"] =
            "Keeps the usage statistics choice of the first-run setup in the browser's setup draft (server memory, nothing stored); creating the " +
            "administrator applies the choice and audits it (usage-statistics.*, channel setup). A missing or wrong setup token is audited as setup.token-rejected.",
        ["POST /account/setup/models"] =
            "Keeps the model choice of the first-run setup in the browser's setup draft (server memory, nothing stored or downloaded); creating the " +
            "administrator applies it and audits it (setup.models-chosen, the model and embedding-profile events). A missing or wrong setup token is " +
            "audited as setup.token-rejected.",
        ["POST /account/passkeys/reauthenticate/options"] =
            "Starts confirming the identity with a passkey (a challenge in memory, nothing stored); the response endpoint audits the outcome.",
        // Client agent: content transfer inside a sync session, audited once per session with totals (agent.sync-started, agent.sync-committed,
        // agent.sync-rejected, agent.sync-aborted; owner decision Q17), never per file or blob.
        ["PUT /api/agent/v1/sessions/{sessionId}/manifest"] = ClientAgentTransfer,
        ["PUT /api/agent/v1/sessions/{sessionId}/changes"] = ClientAgentTransfer,
        ["POST /api/agent/v1/blobs/packs"] = ClientAgentTransfer,
        ["POST /api/agent/v1/blobs/uploads"] = ClientAgentTransfer,
        ["PUT /api/agent/v1/blobs/uploads/{uploadId}/parts/{partNumber}"] = ClientAgentTransfer,
        ["POST /api/agent/v1/blobs/uploads/{uploadId}/complete"] = ClientAgentTransfer,
    };

    private const string ClientAgentTransfer =
        "Content transfer inside an audited sync session: the session is audited with its totals (a refusal for quota as agent.sync-rejected).";

    /// <summary>Security-relevant reads that are audited (exports and downloads of data).</summary>
    public static readonly IReadOnlyList<string> AuditedReads =
    [
        "GET /api/v1/admin/audit/export",
        "GET /api/v1/account/agent/downloads/{fileName}",
        "GET /api/v1/admin/monitoring/diagnostics-package",
        "GET /api/v1/admin/monitoring/requests/export",
        "GET /api/v1/admin/logs/export",
        "GET /api/v1/admin/logs/files",
        "GET /api/v1/monitoring/indexing/runs/{runId:guid}/log/export",
        "GET /api/v1/chat/conversations/{id:guid}/memory.md",
        "GET /api/v1/chat/memory.md",
        "GET /api/v1/chat/usage.csv",
        "GET /api/v1/admin/chat/analytics.csv",
        "GET /api/v1/reports/summary.html",
        "GET /api/v1/reports/summary.pdf",
    ];

    /// <summary>Literals in auditing code that look like action names but are not (settings keys, file names, model ids).</summary>
    private static readonly HashSet<string> NotActions = new(StringComparer.Ordinal)
    {
        "area.action", "host.tray", "contextindex.running", "plugin-store.favorites.synced", "database.json", "download.json", "email.host", "email.password", "email.port", "email.security",
        "instance.id", "knowledge.read", "notifications.telegram.offset", "plugins.packages.allow-unverified", "requests.day", "requests.hour",
        "requests.minute", "resource.day", "resource.hour", "resource.minute", "setup-connector.json", "storage.defaults", "storage.installation-id",
        "telegram.token", "text-embedding-nomic-embed-text-v1.5", "update.available", "update.security", "update.installed", "update.install-failed", "update.install", "updates.state",
        "updates.install.prepared", "updates.install.installed", "updates.install.failed", "updates.install.rolled-back",
        "updates.install.started", "updates.install.backup-confirmed", "updates.install.cancelled", "updates.install.discarded",
        "updates.install.restart-requested", "updates.install.database-restored", "usage-statistics.state", "monitoring.rollups",
        "notifications.email.last-test", "notifications.email.capture-test", "sign-in.sms.last-test", "plugin.license.transfers", "token-analytics.state",
        // Feature usage keys counted next to audited code (not audit actions).
        "oauth.consent.mcp-write", "diagnostics.build-state.viewed",
        // Usage counts of the client agent's synced folders (feature usage keys; the audit actions are agent.source-added and agent.source-removed).
        "agent.source.added", "agent.source.removed",
        // Usage counts of plugin notification types and the token analytics reader (feature usage keys, plugin API 1.6).
        "notifications.plugin-type.available", "notifications.plugin-type.raised", "notifications.plugin-type.registered", "token-analytics.reader.names-resolved",
        // Usage counts of the NPU support (feature usage keys, not audit actions).
        "npu.model.removed", "npu.provider.install-failed",
        // Usage counts of the setup's models step (feature usage keys; the audit action is setup.models-chosen).
        "setup.chat-model.other", "setup.chat-model.recommended", "setup.embedding-model.other", "setup.embedding-model.recommended",
        // Usage counts of the acceleration packs and the catalog install (feature usage keys, not audit actions).
        "execution-provider.device.auto", "execution-provider.device.built-in", "execution-provider.install.started", "execution-provider.install.succeeded",
        "execution-provider.install.failed", "execution-provider.license.accepted", "plugin-catalog.install.ok", "plugin-catalog.install.failed",
        // Observability: the encrypted headers row, metric label names and an OAuth event prefix of the metrics.
        "observability.secret.headers", "user.name", "oauth.token-",
        // Notification kinds of the monitoring module.
        "database.unreachable", "indexing.failed", "indexing.file_errors", "indexing.watch_failed", "storage.connector_check_failed", "storage.cleanup_needed", "storage.large_sqlite",
    };

    private IReadOnlyList<RouteEndpoint> Endpoints() =>
        fixture.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

    private static string Key(RouteEndpoint endpoint) =>
        string.Join(", ", (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Order(StringComparer.Ordinal)) + " " + endpoint.RoutePattern.RawText;

    [Fact]
    public void Every_state_changing_endpoint_is_audited_or_allow_listed()
    {
        var endpoints = Endpoints();
        var mutating = endpoints.Where(e => !IsFramework(e) && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Any(m => MutatingMethods.Contains(m, StringComparer.OrdinalIgnoreCase)) == true)
            .ToList();
        Assert.True(mutating.Count > 100, $"Only {mutating.Count} state-changing endpoints were found.");
        var missing = mutating.Where(e => e.Metadata.GetMetadata<AuditedEndpointMetadata>() is null && !EndpointAllowList.ContainsKey(Key(e)))
            .Select(Key).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0,
            "State-changing endpoints without an audit entry: add .Audited(\"area.action\") (and the action to AuditActions) or an allow-list entry " +
            "with the reason to AuditGuardTests:\n" + string.Join("\n", missing));
        // The allow-list never hides an audited endpoint, and has no entries for endpoints that no longer exist.
        var keys = mutating.Select(Key).ToHashSet(StringComparer.Ordinal);
        var stale = EndpointAllowList.Keys.Where(k => !keys.Contains(k)).ToList();
        Assert.True(stale.Count == 0, "Allow-list entries without an endpoint: " + string.Join(", ", stale));
        Assert.Empty(mutating.Where(e => e.Metadata.GetMetadata<AuditedEndpointMetadata>() is not null && EndpointAllowList.ContainsKey(Key(e))).Select(Key));
    }

    /// <summary>
    /// Blazor pages (they accept form posts) and the circuit hub: UI events run in the circuit, where <c>AuditCircuitHandler</c> sets the actor
    /// and the services the pages call write the audit entries.
    /// </summary>
    private static bool IsFramework(RouteEndpoint endpoint) =>
        endpoint.Metadata.Any(m => m.GetType().Name is "ComponentTypeMetadata" or "HubMetadata")
        || endpoint.RoutePattern.RawText?.StartsWith("/_blazor", StringComparison.Ordinal) == true
        || endpoint.RoutePattern.RawText?.StartsWith("/_framework", StringComparison.Ordinal) == true;

    [Fact]
    public void Security_relevant_reads_are_audited()
    {
        var audited = Endpoints().Where(e => e.Metadata.GetMetadata<AuditedEndpointMetadata>() is not null).Select(Key).ToHashSet(StringComparer.Ordinal);
        var unaudited = AuditedReads.Where(r => !audited.Contains(r)).ToList();
        Assert.True(unaudited.Count == 0, "Security-relevant reads without .Audited(...): " + string.Join(", ", unaudited));
        foreach (var read in Endpoints().Where(e => AuditedReads.Contains(Key(e))))
            Assert.True(AuditActions.Find(read.Metadata.GetMetadata<AuditedEndpointMetadata>()!.Action)!.Read, Key(read));
    }

    [Fact]
    public void Every_endpoint_action_is_a_well_formed_catalog_action()
    {
        foreach (var endpoint in Endpoints())
        {
            if (endpoint.Metadata.GetMetadata<AuditedEndpointMetadata>() is not { } audited) continue;
            Assert.True(AuditActions.IsWellFormed(audited.Action), Key(endpoint));
            Assert.NotNull(AuditActions.Find(audited.Action));
        }
    }

    [Fact]
    public void Mcp_tools_are_read_only()
    {
        // A tool that changes state must audit its action and be listed here; today every tool is read-only.
        var tools = typeof(ContextIndex.Mcp.KnowledgeTools).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            .Select(m => (Method: m, Tool: m.GetCustomAttribute<McpServerToolAttribute>())).Where(t => t.Tool is not null).ToList();
        Assert.NotEmpty(tools);
        Assert.Empty(tools.Where(t => !t.Tool!.ReadOnly || t.Tool.Destructive).Select(t => t.Tool!.Name ?? t.Method.Name));
    }

    [Fact]
    public void Every_cli_command_is_audited_or_explained()
    {
        // The commands are data (ContextIndex.Cli.Framework.CliCatalog): each names the actions it audits; a read-only command names none.
        var commands = ContextIndex.Cli.Framework.CliCatalog.All;
        Assert.True(commands.Count >= 100);
        foreach (var command in commands)
            foreach (var action in command.Audit)
                Assert.True(AuditActions.Find(action) is not null, $"{command.Name}: {action} is not in the catalog");
        // Commands that change state locally say what they audit (service registers the web host with the operating system, which records it).
        var silent = commands.Where(c => c.ReadOnly && c.Name is "projects add" or "projects remove" or "index" or "backup" or "migrate" or "setup-admin").Select(c => c.Name);
        Assert.Empty(silent);
    }

    [Fact]
    public void Every_action_written_in_the_code_is_in_the_catalog()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var areas = AuditActions.Areas.ToHashSet(StringComparer.Ordinal);
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                                 && !f.Contains(Path.DirectorySeparatorChar + "Migrations" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                                 && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            if (!text.Contains("AuditEvent", StringComparison.Ordinal) && !text.Contains("AuditAsync", StringComparison.Ordinal)
                                                                       && !text.Contains("Audited(", StringComparison.Ordinal)) continue;
            foreach (Match match in Regex.Matches(text, "\"(?<name>[a-z][a-z0-9_-]*(\\.[a-z0-9][a-z0-9_-]*){1,2})\""))
            {
                var name = match.Groups["name"].Value;
                if (NotActions.Contains(name) || file.EndsWith("AuditActions.cs", StringComparison.Ordinal)) continue;
                if (AuditActions.Find(name) is null && (areas.Contains(name[..name.IndexOf('.')]) || text.Contains("Action = \"" + name, StringComparison.Ordinal)))
                    unknown.Add($"{name} ({Path.GetRelativePath(root, file)})");
            }
        }
        Assert.True(unknown.Count == 0, "Audit actions missing from AuditActions (or literals to add to NotActions):\n" + string.Join("\n", unknown));
    }

    [Fact]
    public void Catalog_names_are_unique_well_formed_and_renames_point_to_current_actions()
    {
        Assert.Equal(AuditActions.All.Count, AuditActions.All.Select(a => a.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(AuditActions.All, a => Assert.True(AuditActions.IsWellFormed(a.Name), a.Name));
        Assert.All(AuditActions.All, a => Assert.False(string.IsNullOrWhiteSpace(a.Description), a.Name));
        Assert.All(AuditActions.Renamed, r => Assert.NotNull(AuditActions.Find(r.Value)));
        Assert.All(AuditActions.Renamed, r => Assert.Null(AuditActions.All.FirstOrDefault(a => a.Name == r.Key)));
    }

    /// <summary>
    /// The audit page of the documentation site (docs-site/docs/administration/security-and-audit.mdx) lists every action (generated from the
    /// catalog: CONTEXTINDEX_UPDATE_AUDIT_DOCS=1 rewrites the list between the MDX comment markers).
    /// </summary>
    [Fact]
    public void Security_documentation_lists_every_audited_action()
    {
        var path = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "docs-site", "docs", "administration", "security-and-audit.mdx");
        var text = File.ReadAllText(path).ReplaceLineEndings("\n");
        const string start = "{/* audit-actions:start */}", end = "{/* audit-actions:end */}";
        var from = text.IndexOf(start, StringComparison.Ordinal);
        var to = text.IndexOf(end, StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, "security-and-audit.mdx has no audit action list markers.");
        var generated = GenerateActionList();
        var current = text[(from + start.Length)..to];
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_UPDATE_AUDIT_DOCS") == "1" && current != generated)
        {
            File.WriteAllText(path, text[..(from + start.Length)] + generated + text[to..]);
            current = generated;
        }
        Assert.True(current == generated, "security-and-audit.mdx is out of date: run the test with CONTEXTINDEX_UPDATE_AUDIT_DOCS=1.");
    }

    /// <summary>
    /// Every translated audit page (docs-site/i18n/&lt;code&gt;/...) has a row for every action id of the English table: the translated tables are
    /// written by hand, so a new action must be added to all of them in the same change.
    /// </summary>
    [Fact]
    public void Translated_security_documentation_lists_every_action_of_the_english_table()
    {
        var site = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "docs-site");
        var english = ActionTableIds(Path.Combine(site, "docs", "administration", "security-and-audit.mdx"));
        Assert.NotEmpty(english);
        var languages = Directory.GetDirectories(Path.Combine(site, "i18n"));
        Assert.True(languages.Length >= 8, $"Only {languages.Length} translations of the documentation were found.");
        var missing = new List<string>();
        foreach (var language in languages.Order(StringComparer.Ordinal))
        {
            var ids = ActionTableIds(Path.Combine(language, "docusaurus-plugin-content-docs", "current", "administration", "security-and-audit.mdx"));
            missing.AddRange(english.Where(id => !ids.Contains(id)).Select(id => $"{Path.GetFileName(language)}: {id}"));
        }
        Assert.True(missing.Count == 0, "Translated security-and-audit.mdx pages lack actions of the English table:\n" + string.Join("\n", missing));
    }

    /// <summary>The action ids of the table rows between the action list markers of an audit page.</summary>
    private static HashSet<string> ActionTableIds(string path)
    {
        var text = File.ReadAllText(path).ReplaceLineEndings("\n");
        var from = text.IndexOf("{/* audit-actions:start */}", StringComparison.Ordinal);
        var to = text.IndexOf("{/* audit-actions:end */}", StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, path + " has no audit action list markers.");
        return Regex.Matches(text[from..to], @"^\| `(?<id>[^`]+)` \|", RegexOptions.Multiline).Select(m => m.Groups["id"].Value).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The Markdown list of the catalog (one table per area, in catalog order). Sales are closed: the sales actions of the ContextIndex Cloud
    /// and the sales parts of other descriptions are not documented (SalesClosedDocs).
    /// </summary>
    public static string GenerateActionList()
    {
        var builder = new StringBuilder("\n");
        foreach (var area in AuditActions.Areas)
        {
            builder.Append('\n').Append("**").Append(area).Append("**\n\n| Action | Records |\n|---|---|\n");
            foreach (var action in AuditActions.All.Where(a => a.Area == area && !SalesClosedDocs.AuditActions.Contains(a.Name)))
                builder.Append("| `").Append(action.Name).Append("` | ").Append(action.Read ? "*(read)* " : "").Append(SalesClosedDocs.Text(action.Description)).Append(" |\n");
        }
        builder.Append("\nRenamed actions (older entries keep the old name; filters find both): ")
            .AppendJoin(", ", AuditActions.Renamed.Select(r => $"`{r.Key}` → `{r.Value}`")).Append(".\n\n");
        return builder.ToString();
    }
}
