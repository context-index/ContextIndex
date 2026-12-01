// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins.Data;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex plugins data|data-show|data-entries|data-export|data-delete|data-quota</c>: the plugin data store of plugin API 1.6
/// (Administration → Plugins → Plugin data) in both modes: local mode works on the data directory with the same checks and audit log, remote
/// mode calls the HTTP API. Exports and deletions work whatever the plugin's licence says.
/// </summary>
public static class PluginDataCommands
{
    private const string Base = "api/v1/admin/plugins/data";
    private static AccessScope Scope => CliIdentity.Administrator;

    private static readonly CliOption Project = CliOption.Text("project", "id", "Only this project's data.");

    public static IEnumerable<CliCommand> All()
    {
        yield return new("plugins data", "", "The data store of every plugin: entries, size, projects, quota and whether it may write (read-only after its licence ended).",
            CliModes.Both, [], "GET /api/v1/admin/plugins/data", [], async c =>
            {
                if (c.IsRemote)
                {
                    var node = await c.Remote.GetAsync(Base);
                    c.PrintNode(c.Json ? node : node?["plugins"], "pluginId", "entries", "bytes", "projects", "maxBytes", "maxEntries", "writable");
                }
                else
                {
                    using var scope = c.CreateScope();
                    var overview = await Service(scope).GetOverviewAsync(Scope, CancellationToken.None);
                    c.PrintNode(c.Json ? CliContext.ToNode(overview) : CliContext.ToNode(overview.Plugins), "pluginId", "entries", "bytes", "projects", "maxBytes", "maxEntries", "writable");
                }
                return 0;
            });
        yield return new("plugins data-show", "<plugin-id>", "One plugin's data per project and per collection (with its retention), and its quota.", CliModes.Both, [],
            "GET /api/v1/admin/plugins/data/{pluginId}", [], async c =>
            {
                if (c.IsRemote) c.PrintNode(await c.Remote.GetAsync($"{Base}/{E(Plugin(c))}"));
                else
                {
                    using var scope = c.CreateScope();
                    c.PrintNode(CliContext.ToNode(await Service(scope).GetPluginAsync(Scope, Plugin(c), CancellationToken.None)));
                }
                return 0;
            });
        yield return new("plugins data-entries", "<plugin-id>", "The entries of a plugin's data store (metadata only, never the values), in pages.", CliModes.Both,
            [Project, CliOption.Flag("plugin-wide", "Only the plugin-wide entries (no project)."), CliOption.Text("collection", "name", "Only this collection."),
             CliOption.Text("prefix", "text", "Only keys starting with this text."), CliOption.Text("tag", "tag", "Only entries with this tag."),
             CliOption.Text("limit", "n", "Entries per page (1-500, default 100)."), CliOption.Text("after", "token", "The next value of the previous page.")],
            "GET /api/v1/admin/plugins/data/{pluginId}/entries", [], async c =>
            {
                string[] columns = ["projectId", "collection", "key", "kind", "size", "version", "updatedAt", "expiresAt"];
                if (c.IsRemote)
                {
                    var node = await c.Remote.GetAsync(RemoteApi.Query($"{Base}/{E(Plugin(c))}/entries", ("projectId", c.Value("project")),
                        ("pluginWide", c.Has("plugin-wide") ? "true" : null), ("collection", c.Value("collection")), ("prefix", c.Value("prefix")), ("tag", c.Value("tag")),
                        ("limit", c.IntValue("limit")), ("after", c.Value("after"))));
                    Print(c, node, columns);
                }
                else
                {
                    using var scope = c.CreateScope();
                    var list = await Service(scope).ListEntriesAsync(Scope, Plugin(c), new PluginDataListRequest(c.Value("project"), c.Value("collection"), c.Value("prefix"),
                        c.Value("tag"), c.IntValue("limit"), c.Value("after"), c.Has("plugin-wide")), CancellationToken.None);
                    Print(c, CliContext.ToNode(list), columns);
                }
                return 0;
            });
        yield return new("plugins data-export", "<plugin-id>", "Export a plugin's data (all of it, or one project's) as JSON Lines, also after its subscription ended.",
            CliModes.Both, [Project, Output], "GET /api/v1/admin/plugins/data/{pluginId}/export", ["plugin.data.exported"], ExportAsync,
            Details: "The first line is the header (format contextindex.plugin-data, version 1); every further line is one entry with its metadata and its value " +
                     "(json for JSON values, base64 for binary values). The export is audited.");
        yield return new("plugins data-delete", "<plugin-id>", "Delete a plugin's data: all of it, or one project's with --project. Cannot be undone; export it first.",
            CliModes.Both, [Project], "DELETE /api/v1/admin/plugins/data/{pluginId}", ["plugin.data.purged"], async c =>
            {
                c.Confirm(c.Value("project") is { } project
                    ? $"Delete the data plugin {Plugin(c)} stored for project {project}? This cannot be undone."
                    : $"Delete all data of plugin {Plugin(c)}? This cannot be undone.");
                if (c.IsRemote) c.PrintNode(await c.Remote.DeleteAsync(RemoteApi.Query($"{Base}/{E(Plugin(c))}", ("projectId", c.Value("project")))));
                else
                {
                    using var scope = c.CreateScope();
                    c.PrintNode(CliContext.ToNode(await Service(scope).DeleteDataAsync(Scope, Plugin(c), c.Value("project"), CancellationToken.None)));
                }
                return 0;
            }, Confirm: true);
        yield return new("plugins data-quota", "<plugin-id>", "Set the quota of a plugin's data store, or go back to the defaults with --default.", CliModes.Both,
            [CliOption.Text("max-mb", "n", "Largest size in megabytes (1-1048576)."), CliOption.Text("max-entries", "n", "Largest number of entries (1-100000000)."),
             CliOption.Flag("default", "Use the defaults of the server (ContextIndex:Plugins:DataStore).")],
            "PUT /api/v1/admin/plugins/data/{pluginId}/quota", ["plugin.data.quota-changed"], async c =>
            {
                if (!c.Has("default") && !c.Has("max-mb") && !c.Has("max-entries")) throw new CliException("Give --max-mb, --max-entries or --default.");
                if (c.Has("default") && (c.Has("max-mb") || c.Has("max-entries"))) throw new CliException("--default cannot be combined with --max-mb or --max-entries.");
                var request = c.Has("default") ? new PluginDataQuotaRequest(null, null) : new PluginDataQuotaRequest(c.IntValue("max-mb"), c.IntValue("max-entries"));
                if (c.IsRemote)
                    c.PrintNode((await c.Remote.PutAsync($"{Base}/{E(Plugin(c))}/quota", new JsonObject
                    {
                        ["maxMegabytes"] = request.MaxMegabytes, ["maxEntries"] = request.MaxEntries,
                    }))?["summary"]);
                else
                {
                    using var scope = c.CreateScope();
                    c.PrintNode(CliContext.ToNode((await Service(scope).SetQuotaAsync(Scope, Plugin(c), request, CancellationToken.None)).Summary));
                }
                return 0;
            });
    }

    private static string Plugin(CliContext c) => c.Argument(0, "plugin id");

    private static PluginDataService Service(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<PluginDataService>();

    private static void Print(CliContext c, JsonNode? list, string[] columns)
    {
        if (c.Json)
        {
            c.PrintNode(list);
            return;
        }
        c.PrintNode(list?["entries"], columns);
        if (list?["next"]?.GetValue<string>() is { } next) c.Line($"More entries: --after {next}");
    }

    private static async Task<int> ExportAsync(CliContext c)
    {
        if (c.IsRemote)
            return await DownloadAsync(c, RemoteApi.Query($"{Base}/{E(Plugin(c))}/export", ("projectId", c.Value("project"))), "plugin-data.jsonl");
        using var scope = c.CreateScope();
        var export = await Service(scope).PrepareExportAsync(Scope, Plugin(c), c.Value("project"), CancellationToken.None);
        var output = c.Value("output");
        var target = output is null ? Path.GetFullPath(export.FileName) : Directory.Exists(output) ? Path.Combine(output, export.FileName) : Path.GetFullPath(output);
        await using (var file = File.Create(target)) await export.WriteAsync(file, CancellationToken.None);
        c.Line($"Saved {export.Entries:N0} entries ({new FileInfo(target).Length:N0} bytes) to {target}");
        return 0;
    }
}
