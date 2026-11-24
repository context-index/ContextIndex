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
        ["POST /api/v1/admin/plugins/publishers/preview"] = "Read-only: shows a key's fingerprint before it is trusted (trusting it is audited).",
        ["POST /api/v1/manage/projects/{projectId}/storage/check"] = "Read-only connection check of the project's database.",
        ["POST /api/v1/manage/projects/{projectId}/storage/plan"] = "Read-only plan of a storage change (starting the change is audited).",
        ["GET, POST /connect/authorize"] =
            "OAuth protocol endpoint: the handler audits every outcome itself (oauth.consent-granted, oauth.consent-denied, oauth.code-issued).",
        ["POST /connect/token"] = "OAuth protocol endpoint: the token handlers audit oauth.token-issued and oauth.token-rejected.",
        ["POST /connect/revoke"] = "Placeholder answering 400; revocation is handled by the OAuth server and audited as oauth.token-revoked.",
        ["POST /connect/register"] = "Dynamic client registration: the service audits oauth.client-registered.",
        ["POST /mcp/"] = "MCP transport (JSON-RPC over POST): every tool is read-only (Mcp_tools_are_read_only).",
        ["DELETE, GET /mcp"] = "Answers 405: stateless MCP has no sessions to delete.",
        ["POST /account/passkeys/sign-in/options"] =
            "Starts a passkey ceremony: a challenge in memory for 5 minutes, nothing stored; the response endpoint audits login.succeeded or login.failed.",
        ["POST /account/passkeys/two-factor/options"] =
            "Starts a passkey ceremony of the second step (a challenge in memory, nothing stored); the response endpoint audits the outcome.",
        ["POST /account/passkeys/register/options"] =
            "Starts adding a passkey (a challenge in memory, nothing stored; a password confirmation is audited as user.reauthenticated or user.reauthentication-failed); " +
            "the response endpoint audits user.sign-in-method-added or user.sign-in-method-add-failed.",
        ["POST /account/passkeys/reauthenticate/options"] =
            "Starts confirming the identity with a passkey (a challenge in memory, nothing stored); the response endpoint audits the outcome.",
    };

    /// <summary>Security-relevant reads that are audited (exports and downloads of data).</summary>
    public static readonly IReadOnlyList<string> AuditedReads =
    [
        "GET /api/v1/admin/audit/export",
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

    /// <summary>Every CLI command: the actions it audits, or why it is not audited.</summary>
    public static readonly IReadOnlyDictionary<string, string> CliCommands = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["mcp"] = "read-only: the local stdio MCP server; its tools are read-only",
        ["index"] = "audited: indexing.run-queued indexing.run-finished",
        ["search"] = "read-only: a search",
        ["projects"] = "audited: project.created project.deleted",
        ["setup-admin"] = "audited: setup.administrator-created",
        ["setup-token"] = "audited: setup.token-issued",
        ["reset-password"] = "audited: user.password-reset",
        ["reset-sign-in-methods"] = "audited: user.sign-in-methods-reset",
        ["unlock"] = "audited: user.unlocked",
        ["models"] = "audited: model.license-accepted model.download-completed model.download-failed model.deleted",
        ["plugins"] = "audited: plugin.package.installed plugin.package.updated plugin.package.unchanged plugin.package.rejected plugin.package.uninstalled",
        ["version"] = "read-only: prints the version",
        ["migrate"] = "audited: database.schema-upgraded backup.created",
        ["backup"] = "audited: backup.created",
        ["info"] = "read-only: prints facts of the installation",
        ["service"] = "not audited: registers the web host with the operating system (Windows service or systemd unit) and opens no database; " +
                      "the operating system records it",
    };

    /// <summary>Literals in auditing code that look like action names but are not (settings keys, file names, model ids).</summary>
    private static readonly HashSet<string> NotActions = new(StringComparer.Ordinal)
    {
        "area.action", "contextindex.running", "database.json", "download.json", "email.host", "email.password", "email.port", "email.security",
        "instance.id", "knowledge.read", "notifications.telegram.offset", "plugins.packages.allow-unverified", "requests.day", "requests.hour",
        "requests.minute", "resource.day", "resource.hour", "resource.minute", "setup-connector.json", "storage.defaults", "storage.installation-id",
        "telegram.token", "text-embedding-nomic-embed-text-v1.5", "update.available", "update.security", "updates.state", "usage-statistics.state", "monitoring.rollups",
        "notifications.email.last-test", "sign-in.sms.last-test",
        // Observability: the encrypted headers row, metric label names and an OAuth event prefix of the metrics.
        "observability.secret.headers", "user.name", "oauth.token-",
        // Notification kinds of the monitoring module.
        "database.unreachable", "indexing.failed", "indexing.file_errors", "indexing.watch_failed", "storage.connector_check_failed", "storage.large_sqlite",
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
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var source = File.ReadAllText(Path.Combine(root, "src", "ContextIndex.Cli", "CommandLine.cs"));
        var block = source[source.IndexOf("CommandOptions = new", StringComparison.Ordinal)..];
        block = block[..block.IndexOf("};", StringComparison.Ordinal)];
        var commands = Regex.Matches(block, "\\[\"(?<name>[a-z-]+)\"\\]\\s*=").Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        Assert.True(commands.Count >= 10);
        Assert.Equal(commands.Order(StringComparer.Ordinal), CliCommands.Keys.Order(StringComparer.Ordinal));
        foreach (var (command, classification) in CliCommands.Where(c => c.Value.StartsWith("audited: ", StringComparison.Ordinal)))
            foreach (var action in classification["audited: ".Length..].Split(' '))
                Assert.True(AuditActions.Find(action) is not null, $"{command}: {action} is not in the catalog");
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
    /// The audit page of the documentation site (website/docs/administration/security-and-audit.mdx) lists every action (generated from the
    /// catalog: CONTEXTINDEX_UPDATE_AUDIT_DOCS=1 rewrites the list between the MDX comment markers).
    /// </summary>
    [Fact]
    public void Security_documentation_lists_every_audited_action()
    {
        var path = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "website", "docs", "administration", "security-and-audit.mdx");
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

    /// <summary>The Markdown list of the catalog (one table per area, in catalog order).</summary>
    public static string GenerateActionList()
    {
        var builder = new StringBuilder("\n");
        foreach (var area in AuditActions.Areas)
        {
            builder.Append('\n').Append("**").Append(area).Append("**\n\n| Action | Records |\n|---|---|\n");
            foreach (var action in AuditActions.All.Where(a => a.Area == area))
                builder.Append("| `").Append(action.Name).Append("` | ").Append(action.Read ? "*(read)* " : "").Append(action.Description).Append(" |\n");
        }
        builder.Append("\nRenamed actions (older entries keep the old name; filters find both): ")
            .AppendJoin(", ", AuditActions.Renamed.Select(r => $"`{r.Key}` → `{r.Value}`")).Append(".\n\n");
        return builder.ToString();
    }
}
