// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace ContextIndex.Api;

/// <summary>
/// The plugins' UI contributions (extension point <c>ui-contributions</c>: pages, sections, cards, top-bar items, settings sections, themes)
/// under <c>/api/v1/ui-contributions</c>: what the caller sees, their content, their actions and settings; administrators hide single
/// contributions under <c>/api/v1/admin/ui-contributions</c>. Every change is audited. The themes' style sheet is <c>/plugin-themes.css</c>.
/// </summary>
public static class UiContributionEndpoints
{
    public static IEndpointRouteBuilder MapUiContributions(this IEndpointRouteBuilder app)
    {
        Documentation.ApiRequestExamples.Register(typeof(UiVisibilityRequest),
        [
            new("hide", "Hide a card for everyone", new UiVisibilityRequest("acme.analytics/insights/token-savings", true)),
            new("show", "Show it again", new UiVisibilityRequest("acme.analytics/insights/token-savings", false)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(UiActionRequest),
            [new("refresh", "Press a button of a contribution", new UiActionRequest("acme.analytics/insights/token-savings", "refresh"))]);

        var read = app.MapGroup("/api/v1/ui-contributions").RequireAuthorization(Policies.KnowledgeRead)
            .AddEndpointFilter<DomainExceptionFilter>().RequireRateLimiting("api").WithTags("Plugins").WithProblemResponses();
        read.MapGet("", async (HttpContext http, IUiContributions ui) => Results.Ok(await ui.ListAsync(await http.GetAccessScopeAsync(), false, http.RequestAborted)))
            .WithSummary("The plugins' UI contributions the caller sees now (pages, sections, cards, top-bar items, settings sections, themes).")
            .WithDescription("Empty without a selected, licensed ui-contributions plugin. Hidden, unavailable and other audiences' contributions are left out.")
            .Produces<IReadOnlyList<UiContributionView>>();
        read.MapGet("/content", async (HttpContext http, IUiContributions ui, [FromQuery] string key, [FromQuery] string? projectId) =>
                Results.Ok(await ui.RenderAsync(await http.GetAccessScopeAsync(), key, projectId, http.RequestAborted)))
            .WithSummary("The content of a page, section, card or top-bar item: headings, texts, figures, tables, bars, callouts, links and buttons.")
            .WithDescription("key is '<plugin id>/<extension id>/<contribution id>'. failed is true when the plugin failed or was too slow (the UI shows an error card).")
            .Produces<UiRenderedContribution>();
        read.MapGet("/settings", async (HttpContext http, IUiContributions ui, [FromQuery] string key) =>
                Results.Ok(await ui.GetSettingsAsync(await http.GetAccessScopeAsync(), key, http.RequestAborted)))
            .WithSummary("A settings section of a plugin: its fields, options and stored values (your own, or the installation's for administrators).")
            .Produces<TopBarSettingsView>();
        read.MapGet("/downloads/{token}", async (HttpContext http, IUiContributions ui, string token) =>
                SendDownload(http, await ui.OpenDownloadAsync(await http.GetAccessScopeAsync(), token, http.RequestAborted)))
            .Audited("ui-contribution.file-downloaded")
            .WithSummary("Download the file a plugin's button generated (the link of the action's outcome).")
            .WithDescription("The url of download in the outcome of POST /api/v1/ui-contributions/actions: valid for 5 minutes and only for the user who pressed " +
                             "the button. Always an attachment (CSV, JSON, PDF, text or Excel; never shown inline), never cached. Every download is audited " +
                             "with the plugin, the file name, its size and its SHA-256. 404 when the link is unknown, expired or another user's.")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");

        var write = app.MapGroup("/api/v1/ui-contributions").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Plugins").WithProblemResponses();
        write.MapPost("/actions", async (HttpContext http, IUiContributions ui, UiActionRequest request) =>
                Results.Ok(await ui.InvokeAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("ui-contribution.action")
            .WithSummary("Press a button of a contribution's content (only the buttons its content offers now).")
            .Produces<UiActionOutcome>();
        write.MapPut("/settings", async (HttpContext http, IUiContributions ui, TopBarSettingsRequest request) =>
                Results.Ok(await ui.SaveSettingsAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("ui-contribution.settings-changed")
            .WithSummary("Change a plugin's settings section (only values its form offers; fields left out keep their values).")
            .Produces<TopBarSettingsView>();

        var admin = app.MapGroup("/api/v1/admin/ui-contributions").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Administration").WithProblemResponses();
        admin.MapGet("", async (HttpContext http, IUiContributions ui) => Results.Ok(await ui.ListAsync(await http.GetAccessScopeAsync(), true, http.RequestAborted)))
            .WithSummary("Every UI contribution of the selected, licensed plugins, with the hidden and unavailable ones (and the top-bar-indicators figures).")
            .Produces<IReadOnlyList<UiContributionView>>();
        admin.MapPut("/hidden", async (HttpContext http, IUiContributions ui, UiVisibilityRequest request) =>
                Results.Ok(await ui.SetHiddenAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("ui-contribution.visibility-changed")
            .WithSummary("Hide a UI contribution for everyone, or show it again.")
            .Produces<UiContributionView>();

        // The themes' style sheet for every page, including the sign-in pages (empty without a theme).
        app.MapGet("/plugin-themes.css", async (HttpContext http, IUiContributions ui) =>
        {
            var (css, etag) = await ui.ThemeStylesheetAsync(http.RequestAborted);
            http.Response.Headers.ETag = etag;
            http.Response.Headers.CacheControl = "no-cache";
            return http.Request.Headers.IfNoneMatch == etag ? Results.StatusCode(StatusCodes.Status304NotModified) : Results.Text(css, "text/css; charset=utf-8");
        }).AllowAnonymous().WithTags("System").ExcludeFromDescription();
        return app;
    }

    /// <summary>A plugin's file: always an attachment with its checked name and media type, never sniffed, never cached, in a sandbox.</summary>
    private static IResult SendDownload(HttpContext http, UiDownloadFile file)
    {
        var headers = http.Response.Headers;
        headers[HeaderNames.XContentTypeOptions] = "nosniff";
        headers[HeaderNames.CacheControl] = "private, no-store";
        headers[HeaderNames.ContentSecurityPolicy] = "default-src 'none'; sandbox";
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(file.FileName);
        headers[HeaderNames.ContentDisposition] = disposition.ToString();
        headers["X-Content-SHA256"] = file.Sha256;
        return Results.Bytes(file.Content, file.MediaType);
    }
}
