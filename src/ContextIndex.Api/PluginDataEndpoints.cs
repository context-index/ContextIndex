// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins.Data;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The plugin data store (plugin API 1.6) under <c>/api/v1/admin/plugins/data</c>, with the rules of the plugin administration (administrators,
/// sessions, CSRF header, rate limit): the usage and quota of every plugin, one plugin's data per project and collection, its entries (metadata,
/// never values), the export as JSON Lines, the deletion of a plugin's data (or one project's) and the quota. Exports and deletions work whatever
/// the plugin's licence says; every change and every export is audited.
/// </summary>
public static class PluginDataEndpoints
{
    public static IEndpointRouteBuilder MapPluginData(this IEndpointRouteBuilder app)
    {
        var data = app.MapGroup("/api/v1/admin/plugins/data").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting(PluginEndpoints.RateLimitPolicy).WithMetadata(new RequestSizeLimitAttribute(PluginEndpoints.MaxRequestBodyBytes))
            .WithTags("Administration").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        data.MapGet("", async (HttpContext http, PluginDataService service) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The data store of every plugin that stores data, has a quota or is active: entries, size, projects, quota and whether it may write.")
            .WithDescription("writable is false while the plugin's licence is not usable (readOnlyReason says why): the data stays readable, exportable and deletable.")
            .Produces<PluginDataOverview>();

        data.MapGet("/{pluginId}", async (HttpContext http, PluginDataService service, string pluginId) =>
                Results.Ok(await service.GetPluginAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .WithSummary("One plugin's data: usage per project (projectId null: the plugin-wide entries) and per collection with its retention, and the quota.")
            .Produces<PluginDataDetails>();

        data.MapGet("/{pluginId}/entries", async (HttpContext http, PluginDataService service, string pluginId, string? projectId, bool? pluginWide, string? collection,
                    string? prefix, string? tag, int? limit, string? after) =>
                Results.Ok(await service.ListEntriesAsync(await http.GetAccessScopeAsync(), pluginId,
                    new PluginDataListRequest(projectId, collection, prefix, tag, limit, after, pluginWide ?? false), http.RequestAborted)))
            .WithSummary("The entries of a plugin's data store (metadata only: key, kind, size, SHA-256, version, ETag, tags, times; never the values), in pages.")
            .WithDescription("Filters: projectId (one project), pluginWide=true (only the plugin-wide entries), collection, prefix (of the key), tag. limit 1-500 (default 100); " +
                             "pass next as after for the next page. Expired entries are not listed.")
            .Produces<PluginDataEntryList>();

        data.MapGet("/{pluginId}/export", async (HttpContext http, PluginDataService service, string pluginId, string? projectId) =>
            {
                // The download link of Administration → Plugins → Plugin data uses the browser session: counted and audited as the user interface.
                var scope = await http.GetAccessScopeAsync();
                if (http.User.FindFirst(ContextIndexClaims.AuthMethod)?.Value is not ("api_key" or "oauth")) scope = scope with { Channel = AuditChannels.Ui };
                var export = await service.PrepareExportAsync(scope, pluginId, projectId, http.RequestAborted);
                return Results.Stream(stream => export.WriteAsync(stream, http.RequestAborted), PluginDataExport.ContentType, export.FileName);
            })
            .Audited("plugin.data.exported")
            .WithSummary("Export a plugin's data (all of it, or one project's with projectId) as JSON Lines, also after its subscription ended (audited).")
            .WithDescription("The first line is the header (format contextindex.plugin-data, version 1, pluginId, projectId, exportedAt, entries); every further line is one entry " +
                             "with its metadata and its value: json for JSON values, base64 for binary values.")
            .Produces(StatusCodes.Status200OK, contentType: PluginDataExport.ContentType);

        data.MapDelete("/{pluginId}", async (HttpContext http, PluginDataService service, string pluginId, string? projectId) =>
                Results.Ok(await service.DeleteDataAsync(await http.GetAccessScopeAsync(), pluginId, projectId, http.RequestAborted)))
            .Audited("plugin.data.purged")
            .WithSummary("Delete a plugin's data: all of it, or one project's with projectId. Cannot be undone; export it first.")
            .WithDescription("Works whatever the plugin's licence says and whether the plugin is installed. Returns the number of entries and bytes removed.")
            .Produces<PluginDataDeleteResult>();

        data.MapPut("/{pluginId}/quota", async (HttpContext http, PluginDataService service, string pluginId, PluginDataQuotaRequest request) =>
                Results.Ok(await service.SetQuotaAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("plugin.data.quota-changed")
            .WithSummary("Set the quota of a plugin's data store (maxMegabytes 1-1048576, maxEntries 1-100000000); both null: back to the defaults.")
            .WithDescription("A smaller quota than the stored data keeps the data; further writes are refused until it fits. The largest value of one entry is the server " +
                             "setting ContextIndex:Plugins:DataStore:MaxValueKilobytes.")
            .Accepts<PluginDataQuotaRequest>("application/json")
            .Produces<PluginDataDetails>();
        return app;
    }
}
