// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Mcp;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>The commands of the first versions: the MCP server, indexing, search, setup, schema, backups, info, version and the service.</summary>
public static class CoreCommands
{
    public static IEnumerable<CliCommand> All()
    {
        yield return new("mcp", "", "Run the local read-only MCP server on stdio (for coding agents).", CliModes.Local, [], null, [], RunMcpAsync);
        yield return new("index", "[project ...]", "Index projects: in this process (local), or queue runs on the server (remote; --wait follows them).",
            CliModes.Both, [CliOption.Flag("full", "Full rebuild: re-read every file."), CliOption.Flag("wait", "Remote: follow the queued runs until they finish.")],
            "POST /api/v1/manage/projects/{id}/index", ["indexing.run-queued", "indexing.run-finished"], IndexAsync,
            Details: "Local mode indexes in this process (all enabled projects by default) and refuses a project the server is indexing at the same time. " +
                     "Remote mode queues a run per project on the server (like Index now in the web UI); the run's live progress: contextindex runs show <run> --watch.");
        yield return new("search", "<query>", "Search the index (hybrid, keyword or semantic).", CliModes.Both,
        [
            CliOption.Text("project", "id", "Search this project only (repeatable).", repeatable: true), CliOption.Text("mode", "mode", "hybrid (default), keyword or semantic."),
            CliOption.Text("limit", "n", "Results per page (default 10, at most 50)."), CliOption.Text("page", "n", "The page (default 1)."),
            CliOption.Text("kind", "kind", "Only documents of this kind (repeatable).", repeatable: true), CliOption.Text("branch", "name", "Only this Git branch."),
            CliOption.Text("path-prefix", "path", "Only paths starting with this prefix."), CliOption.Flag("include-linked", "Also search the linked projects."),
        ], "GET /api/v1/search", [], SearchAsync);
        yield return new("setup-admin", "[user]", "Create the first administrator and print its 10 recovery codes once (password: prompt or CONTEXTINDEX_ADMIN_PASSWORD).",
            CliModes.Local, [CliOption.Text("display-name", "name", "The name shown."), CliOption.Text("email", "address", "The e-mail address.")], null,
            ["setup.administrator-created"], SetupAdminAsync);
        yield return new("setup-token", "", "Where to find the first-run setup token; --new issues a new one (valid 30 minutes) and prints it.", CliModes.Local,
            [CliOption.Flag("new", "Issue a new token (the previous one stops working).")], null, ["setup.token-issued"], SetupTokenAsync);
        yield return new("migrate", "[status]", "Show (status) or apply pending schema migrations of the management and project databases (docs/UPGRADING.md).",
            CliModes.Local,
            [
                CliOption.Flag("status", "Only show the status."), CliOption.Flag("confirm-backup", "PostgreSQL: confirm that a backup (pg_dump) was made."),
                CliOption.Flag("skip-backup", "SQLite: skip the verified backup before the upgrade."),
            ], null, ["database.schema-upgraded", "backup.created"], c => WithParsed(c, AdminCommands.MigrateAsync));
        yield return new("backup", "", "Verified backup of the SQLite databases, the key ring and database.json.", CliModes.Local,
            [CliOption.Text("output", "dir", "The backup folder (default: the configured backup directory)."), CliOption.Flag("management-only", "Only the management database.")],
            null, ["backup.created"], c => WithParsed(c, AdminCommands.BackupAsync));
        yield return new("backup verify", "<dir>", "Check a backup against its manifest (hashes, SQLite integrity).", CliModes.Local, [], null, [],
            c => WithParsed(c, AdminCommands.BackupAsync, "verify"));
        yield return new("info", "", "Version, build, runtime, data directory, database and model status as JSON (the only format).", CliModes.Local, [], null, [], InfoAsync);
        yield return new("version", "", "Show the version, the runtime and the plugin API (--version prints only the version number).", CliModes.Local, [], null, [],
            c => Task.FromResult(AdminCommands.PrintVersion(c.Out, verbose: true)));
        foreach (var verb in new[] { "install", "uninstall", "status" })
            yield return new("service " + verb, "", verb switch
                {
                    "install" => "Run the web host as a Windows service, systemd service or launchd daemon (docs/DEPLOYMENT.md, \"Running as a service\").",
                    "uninstall" => "Remove the Windows service, systemd service or launchd daemon.",
                    _ => "Show whether the service is installed and running (exit 0 running, 3 stopped, 4 not installed).",
                }, CliModes.Local, verb == "install"
                    ? [CliOption.Text("web", "path", "The web host executable."), CliOption.Text("name", "name", "The service name (default ContextIndex)."),
                       CliOption.Text("account", "account", "Windows: LocalService (default), NetworkService or LocalSystem."),
                       CliOption.Text("user", "user", "Linux and macOS: the system user (default contextindex, on macOS _contextindex)."), CliOption.Flag("no-start", "Register without starting.")]
                    : [CliOption.Text("name", "name", "The service name (default ContextIndex).")],
                null, [], c => Task.FromResult(ServiceCommands.Run(ParsedCommand.From(c, verb))),
                Details: "Opens no database; the operating system records the change.");
        yield return new("tray", "", "Show the ContextIndex server's status in the notification area (Windows; CONTEXTINDEX_SERVER_TRAY=0 disables it).",
            CliModes.Local,
            [CliOption.Text("urls", "list", "Semicolon-separated server URLs to show (internal: the server passes its own when it starts the icon).")],
            null, [], ContextIndex.Cli.Tray.ServerTrayCommand.RunAsync,
            Details: "Started beside the web host when it runs with a desktop (never as a Windows service); distinct from the client agent's own " +
                     "tray icon (contextindex-agent tray). Opens no database.");
        foreach (var verb in new[] { "install", "status", "uninstall" })
            yield return new("searxng " + verb, "", verb switch
                {
                    "install" => "Download, install and configure a local SearXNG instance for the AI chat's web search (no Docker, no uWSGI).",
                    "uninstall" => "Remove the installed SearXNG instance (source, virtual environment, settings).",
                    _ => "Show whether a SearXNG instance is installed, and its endpoint.",
                }, CliModes.Local, verb == "install"
                    ? [CliOption.Text("data", "dir", "The data directory (default: this user's own)."), CliOption.Text("name", "name", "The instance name (default ContextIndex).")]
                    : [CliOption.Text("data", "dir", "The data directory (default: this user's own).")],
                null, [], c => SearxngCommands.RunAsync(ParsedCommand.From(c, verb), CancellationToken.None),
                Details: "Opens no database; files under the data directory's searxng/ folder are written or removed. Running the installed " +
                         "instance is done by the web host (Administration > AI chat > web search > \"Managed by ContextIndex\").");
    }

    private static async Task<int> WithParsed(CliContext c, Func<IServiceProvider, ParsedCommand, Task<int>> run, string? sub = null)
    {
        await using var provider = CliHost.BuildServices(c.Configuration, null);
        try
        {
            return await run(provider, ParsedCommand.From(c, sub));
        }
        finally
        {
            await CliFeatureUsage.StoreAsync(provider);
        }
    }

    private static async Task<int> RunMcpAsync(CliContext c)
    {
        // stdout carries the MCP protocol; all logging goes to stderr.
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true, Configuration = new ConfigurationManager() });
        builder.Configuration.AddConfiguration(c.Configuration);
        CliHost.AddCore(builder.Services, builder.Configuration, ContextIndexHostKind.McpStdio);
        builder.Services.AddContextIndexMcpStdio();
        using var host = builder.Build();
        // Stored with the tool calls by the feature usage flush service of this host (every five minutes and at the end).
        host.Services.GetRequiredService<Core.Usage.FeatureUsageCounters>().Count(Core.Usage.FeatureUsageKeys.Cli, CliApplication.UsageKey(c.Command, remote: false));
        // The stdio MCP server is read-only: it never creates or upgrades a schema and refuses newer ones.
        await host.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(SchemaOwner.McpStdio, CancellationToken.None);
        await host.RunAsync();
        return 0;
    }

    private static async Task<int> IndexAsync(CliContext c)
    {
        if (c.IsRemote) return await IndexRemoteAsync(c);
        var services = c.Services;
        var projectIds = c.Arguments.Count > 0 ? c.Arguments.ToList() : null;
        using var scope = services.CreateScope();
        var all = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(Core.Security.AccessScope.LocalAdministrator("cli"));
        var targets = projectIds ?? all.Where(p => p.Enabled).Select(p => p.Id).ToList();
        if (targets.Count == 0) throw new CliException("No projects to index. Create one with 'contextindex projects add'.");
        var exit = 0;
        foreach (var projectId in targets)
        {
            // Same cross-process lease as the web host's coordinator: never index a project twice at the same time.
            using var lease = ProjectIndexLease.TryAcquire(services.GetRequiredService<Core.Settings.IDataPaths>(), projectId);
            if (lease is null)
            {
                c.Error.WriteLine($"{projectId}: the project is being indexed by another process (e.g. the ContextIndex web host); try again later, or queue a run " +
                                  "on the server with --server.");
                exit = 1;
                continue;
            }
            using var runScope = services.CreateScope();
            var db = runScope.ServiceProvider.GetRequiredService<IIndexingDb>();
            var run = new IndexRun
            {
                ProjectId = projectId, Trigger = IndexTrigger.Cli, FullRebuild = c.Has("full"), Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow,
                RequestedBy = CliIdentity.ActorName,
            };
            db.IndexRuns.Add(run);
            await db.SaveChangesAsync();
            using var cts = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cts.Cancel(); };
            Console.CancelKeyPress += cancel;
            try
            {
                await IndexRunAudit.WriteAsync(runScope.ServiceProvider, IndexRunAudit.Queued(run, merged: false));
                c.Line($"Indexing {projectId}...");
                await runScope.ServiceProvider.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                run.Status = IndexRunStatus.Cancelled;
            }
            catch (Exception ex)
            {
                run.Status = IndexRunStatus.Failed;
                run.Error ??= ex.Message;
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
            }
            run.FinishedAt = DateTimeOffset.UtcNow;
            if (await IndexRunFinalState.SaveAsync(services.GetRequiredService<IServiceScopeFactory>(), db, run,
                    services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(CoreCommands))))
            {
                var finished = IndexRunAudit.Finished(run);
                finished.Actor = "";
                using var auditScope = services.CreateScope();
                await IndexRunAudit.WriteAsync(auditScope.ServiceProvider, finished);
            }
            else exit = 1;
            c.Line($"{projectId}: {run.Status} — {run.Summary ?? run.Error}");
            if (run.Status is not (IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors)) exit = 1;
        }
        return exit;
    }

    private static async Task<int> IndexRemoteAsync(CliContext c)
    {
        var targets = c.Arguments.ToList();
        if (targets.Count == 0)
        {
            var projects = await c.Remote.GetAsync("api/v1/manage/projects") as JsonArray ?? [];
            targets = projects.OfType<JsonObject>().Where(p => p["enabled"]?.GetValue<bool>() != false).Select(p => p["id"]!.GetValue<string>()).ToList();
        }
        if (targets.Count == 0) throw new CliException("No projects to index.");
        var runs = new List<(string Project, string Run)>();
        foreach (var project in targets)
        {
            var run = await c.Remote.PostAsync($"api/v1/manage/projects/{E(project)}/index", new JsonObject { ["fullRebuild"] = c.Has("full") });
            var id = run?["id"]?.GetValue<string>() ?? "";
            runs.Add((project, id));
            if (!c.Json) c.Line($"{project}: run {id} {run?["status"]?.GetValue<string>()?.ToLowerInvariant() ?? "queued"}");
            else c.Out.WriteLine(run?.ToJsonString());
        }
        if (!c.Has("wait")) return 0;
        var exit = 0;
        foreach (var (project, run) in runs)
            if (await IndexingCommands.WatchRunAsync(c, run) is not ("Succeeded" or "CompletedWithErrors")) exit = 1;
        return exit;
    }

    private static async Task<int> SearchAsync(CliContext c)
    {
        if (c.Arguments.Count == 0) throw new CliException("Usage: " + c.Command.Usage);
        var query = string.Join(' ', c.Arguments);
        var limit = c.IntValue("limit") ?? 10;
        if (c.IsRemote)
        {
            var result = await c.Remote.GetAsync(RemoteApi.Query("api/v1/search", ("q", query), ("mode", c.Value("mode")), ("project", c.Values("project")),
                ("kind", c.Values("kind")), ("branch", c.Value("branch")), ("pathPrefix", c.Value("path-prefix")),
                ("includeLinked", c.Has("include-linked") ? true : null), ("page", c.IntValue("page")), ("pageSize", limit)));
            if (c.Json) { c.PrintNode(result); return 0; }
            foreach (var warning in result?["warnings"]?.AsArray() ?? []) c.Error.WriteLine("warning: " + warning);
            c.Line($"{result?["totalResults"]} result(s), mode {result?["modeUsed"]}, {result?["elapsedMs"]} ms" +
                   RerankSummary(result?["reranking"]?["status"]?.GetValue<string>(), result?["reranking"]?["name"]?.GetValue<string>(), result?["reranking"]?["reason"]?.GetValue<string>()));
            foreach (var r in result?["results"]?.AsArray() ?? [])
            {
                c.Line($"\n[{r?["score"]?.GetValue<double>():0.000}] {r?["projectId"]}:{r?["source"]}/{r?["path"]}:{r?["excerptStartLine"]}-{r?["excerptEndLine"]}  ({r?["matchedBy"]}) {r?["title"]}");
                foreach (var line in (r?["excerpt"]?.GetValue<string>() ?? "").Split('\n').Take(6)) c.Line("    " + line);
            }
            return 0;
        }
        using var scope = c.CreateScope();
        var local = await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(Core.Security.AccessScope.LocalReader("cli"), new SearchRequest
        {
            Query = query, Mode = c.Value("mode") ?? SearchModes.Hybrid, Projects = c.Values("project") is { Count: > 0 } p ? p : null,
            DocumentKinds = c.Values("kind") is { Count: > 0 } k ? k : null, Branch = c.Value("branch"), PathPrefix = c.Value("path-prefix"),
            IncludeLinkedProjects = c.Has("include-linked"), Page = c.IntValue("page") ?? 1, PageSize = limit,
        }, CancellationToken.None);
        if (c.Json) { c.Print(local); return 0; }
        foreach (var warning in local.Warnings) c.Error.WriteLine("warning: " + warning);
        c.Line($"{local.TotalResults} result(s), mode {local.ModeUsed}, {local.ElapsedMs} ms" +
               RerankSummary(local.Reranking?.Status, local.Reranking?.Name, local.Reranking?.Reason));
        foreach (var r in local.Results)
        {
            c.Line($"\n[{r.Score:0.000}] {r.ProjectId}:{r.Source}/{r.Path}:{r.ExcerptStartLine}-{r.ExcerptEndLine}  ({r.MatchedBy}) {r.Title}");
            foreach (var line in r.Excerpt.Split('\n').Take(6)) c.Line("    " + line);
        }
        return 0;
    }

    /// <summary>", reranked by X" / ", fused order (reranker X: timeout)" for the summary line of a search; empty without a reranker.</summary>
    internal static string RerankSummary(string? status, string? name, string? reason) => status switch
    {
        Core.Extensions.SearchRerankStatuses.Applied => $", reranked by {name}",
        Core.Extensions.SearchRerankStatuses.Fallback => $", fused order (reranker {name}: {reason})",
        _ => "",
    };

    private static async Task<int> SetupAdminAsync(CliContext c)
    {
        using var scope = c.CreateScope();
        var setup = scope.ServiceProvider.GetRequiredService<SetupService>();
        if (!await setup.IsSetupRequiredAsync()) throw new CliException("An administrator already exists.");
        var user = c.OptionalArgument(0) ?? "admin";
        var password = c.ReadSecret("Administrator password (min. 12 characters): ", "CONTEXTINDEX_ADMIN_PASSWORD");
        var administrator = await setup.CreateAdministratorAsync(user, c.Value("display-name") ?? user, password, c.Value("email"));
        var codes = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GenerateAsync(administrator, CancellationToken.None, "cli",
            "printed by contextindex setup-admin");
        c.Line($"Administrator '{user}' created.");
        c.Line();
        c.Line("Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):");
        c.Line();
        for (var i = 0; i < codes.Codes.Count; i++) c.Line($"  {i + 1,2}. {codes.Codes[i]}");
        c.Line();
        c.Line("If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:");
        c.Line("'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.");
        c.Line("A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.");
        return 0;
    }

    private static async Task<int> SetupTokenAsync(CliContext c)
    {
        var services = c.Services;
        using var scope = services.CreateScope();
        if (!await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync())
            throw new CliException("Setup is complete: an administrator exists, so no setup token is needed or accepted.");
        var tokens = services.GetRequiredService<ISetupTokenStore>();
        if (!c.Has("new"))
        {
            var state = tokens.GetState();
            c.Line(state switch
            {
                { Exists: true, Expired: false, ExpiresAt: { } expires } =>
                    $"A setup token is valid for {Math.Max(1, (int)Math.Ceiling((expires - DateTimeOffset.UtcNow).TotalMinutes))} more minute(s) " +
                    $"(until {ContextIndex.Infrastructure.Setup.SetupTokenBanner.ServerTime(expires)}).",
                { Exists: true } => "The last setup token has expired.",
                _ => "No setup token has been issued yet.",
            });
            c.Line("Only its hash is stored. The server prints the token in its console and its log when it starts (journalctl -u contextindex,");
            c.Line("Windows Event Viewer > Application > ContextIndex, docker logs <container>). To issue a new one (the previous one stops");
            c.Line("working), run: contextindex setup-token --new   (as the account that runs the server, e.g. sudo -u contextindex ...)");
            return 0;
        }
        var hadToken = tokens.GetState().Exists;
        var token = tokens.Issue();
        await services.GetRequiredService<Core.Auditing.IAuditLog>().WriteAsync(new Core.Auditing.AuditEvent
        {
            Action = "setup.token-issued",
            Details = "issued by contextindex setup-token --new (previous token " + (hadToken ? "replaced" : "none") + "); printed on its console (the value is not recorded)",
        });
        var options = services.GetRequiredService<ContextIndexOptions>();
        var url = string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? null : options.PublicBaseUrl.TrimEnd('/') + "/account/setup";
        c.Out.Write(Infrastructure.Setup.SetupTokenBanner.Render(Infrastructure.Setup.SetupTokenBanner.Lines(token, url),
            Infrastructure.Setup.SetupTokenBanner.ConsoleSupportsColors()));
        return 0;
    }

    private static async Task<int> InfoAsync(CliContext c)
    {
        var services = c.Services;
        var composition = services.GetRequiredService<EffectiveDatabase>();
        var paths = services.GetRequiredService<DataPaths>();
        using var scope = services.CreateScope();
        var projects = await scope.ServiceProvider.GetRequiredService<ProjectService>().ListAsync(Core.Security.AccessScope.LocalAdministrator("cli"));
        var build = Core.Versioning.ProductInfo.Current;
        var downloads = services.GetRequiredService<ModelDownloadService>();
        // JSON, the only format of info (--json says so explicitly): the facts of `version` (build time, runtime, plugin API) and of
        // `models list` as well, every property camelCase, and the version's '+' written as is (the default encoder escaped it).
        c.Line(JsonSerializer.Serialize(new
        {
            version = build.Version, channel = build.Channel, commit = build.Commit,
            buildTime = build.BuildTimestamp?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            buildTimeApproximate = build.BuildTimestampApproximate,
            runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            runtimeIdentifier = Core.Versioning.ProductInfo.RuntimeIdentifier,
            pluginApi = Core.Plugins.PluginSdk.ApiVersion,
            dataDirectory = paths.DataDirectory, database = composition.Provider.ToString(), databaseSource = composition.Source,
            connection = DatabaseBootstrap.Redact(composition.ConnectionString), projects = projects.Count,
            models = ModelCatalog.Available.Select(m => new { id = m.Id, displayName = m.DisplayName, installed = downloads.GetState(m.Id).Installed }),
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        return 0;
    }
}
