// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.ComponentModel;
using ContextIndex.Infrastructure.Plugins.Data;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace ContextIndex.Mcp;

/// <summary>
/// The plugin data store (plugin API 1.6) over MCP, read-only: the listing and the export of what plugins stored. Administrators see every
/// entry; other callers only the entries of projects they may read (never a plugin's plugin-wide entries). Nothing here writes or deletes.
/// </summary>
public sealed partial class KnowledgeTools
{
    [McpServerTool(Name = "list_plugin_data", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List what plugins stored in their data store (plugin API 1.6), read-only. Without pluginId: per plugin the number of entries, size, projects and whether it may write (writable is false after its licence ended: the data stays readable). With pluginId: the entries (project, collection, key, kind, size, SHA-256, version, ETag, tags, times; never the values) in pages (pass next as after). Administrators see every entry, other callers the entries of the projects they may read. Read values with export_plugin_data.")]
    public Task<object> ListPluginData(
        [Description("Plugin id (manifest id). Omit for the usage of every plugin.")] string? pluginId = null,
        [Description("Only this project's entries.")] string? projectId = null,
        [Description("Only this collection.")] string? collection = null,
        [Description("Only keys starting with this text.")] string? keyPrefix = null,
        [Description("Only entries with this tag.")] string? tag = null,
        [Description("Entries per page (default 50, max 500).")] int limit = 50,
        [Description("The next value of the previous page.")] string? after = null,
        CancellationToken cancellationToken = default) =>
        RunAsync("list_plugin_data", (scope, sp) => sp.GetRequiredService<PluginDataService>().ListForReaderAsync(scope, pluginId,
            new PluginDataListRequest(projectId, collection, keyPrefix, tag, limit, after), cancellationToken), cancellationToken);

    [McpServerTool(Name = "export_plugin_data", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Export a plugin's stored entries with their values (plugin API 1.6), read-only and audited: JSON values as JSON (json), binary values as Base64 (base64), with project, collection, key, version, ETag, tags and times. At most limit entries and about one megabyte of values per call (valuesTruncated: some values were left out; ask for fewer entries); pass next as after for the next page. Works after a plugin's licence ended. Administrators see every entry, other callers the entries of the projects they may read.")]
    public Task<PluginDataExportPage> ExportPluginData(
        [Description("Plugin id (manifest id).")] string pluginId,
        [Description("Only this project's entries.")] string? projectId = null,
        [Description("Only this collection.")] string? collection = null,
        [Description("Only keys starting with this text.")] string? keyPrefix = null,
        [Description("Only entries with this tag.")] string? tag = null,
        [Description("Entries per page (default 100, max 500).")] int limit = 100,
        [Description("The next value of the previous page.")] string? after = null,
        CancellationToken cancellationToken = default) =>
        RunAsync("export_plugin_data", (scope, sp) => sp.GetRequiredService<PluginDataService>().ExportForReaderAsync(scope, pluginId,
            new PluginDataListRequest(projectId, collection, keyPrefix, tag, limit, after), cancellationToken), cancellationToken);
}
