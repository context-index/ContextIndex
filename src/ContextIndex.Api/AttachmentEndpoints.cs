// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Attachments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace ContextIndex.Api;

/// <summary>
/// Attachments (PDF, Office files, images) of the knowledge index (docs: "Attachments"): their details, the original file for a reader of the
/// project (session or API key), short-lived download links (audited) and the link's anonymous download. Files are read from their source folder
/// at request time and streamed; nothing is cached.
/// </summary>
public static class AttachmentEndpoints
{
    /// <summary>Maps the attachment endpoints of the read group (<c>/api/v1</c>, reader permission) and the anonymous download of a link.</summary>
    public static void MapAttachments(RouteGroupBuilder read, IEndpointRouteBuilder app)
    {
        read.MapGet("/documents/{id:long}/attachment", async (HttpContext http, AttachmentService attachments, long id) =>
                Results.Ok(await attachments.GetAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("Details of an attachment (PDF, Word, PowerPoint, Excel file or image).")
            .WithDescription("Format, media type, size, the pages, slides or sheets with the lines of their text in the indexed document, image dimensions, the " +
                             "file's metadata and the documents that show or link it (with their alt texts and link texts). 404 for other documents.")
            .Produces<AttachmentDetails>();

        read.MapGet("/documents/{id:long}/file", async (HttpContext http, AttachmentService attachments, long id, bool? inline) =>
                Send(http, await attachments.OpenAsync(await http.GetAccessScopeAsync(), id, inline ?? false, http.RequestAborted)))
            .WithSummary("The original file of an attachment (download, or inline for images and PDF files).")
            .WithDescription("Streams the file from its source folder (reader of the project; session or API key). inline=true opens images and PDF files in " +
                             "the browser (append #page=N to open a PDF at a page); other formats are always downloaded. Downloads are audited " +
                             "(attachment.downloaded), inline previews are not. 404 when the file is no longer in its folder.")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");

        read.MapPost("/documents/{id:long}/download-link", async (HttpContext http, AttachmentService attachments, long id, bool? inline) =>
                Results.Ok(await attachments.IssueLinkAsync(await http.GetAccessScopeAsync(), id, inline ?? false, BaseUrl(http), http.RequestAborted)))
            .AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .Audited("attachment.download-link-issued")
            .WithSummary("Issue a short-lived download link of an attachment.")
            .WithDescription("The link downloads the file without other credentials until expiresAt (settings: Attachments, 1-60 minutes, default 10). It is " +
                             "bound to the caller (who must still be able to read the project) and to the indexed version of the file. inline=true opens " +
                             "images and PDF files in the browser. Every link issued is audited.")
            .Produces<AttachmentDownloadLink>();

        app.MapGet(AttachmentService.DownloadPath, async (HttpContext http, AttachmentService attachments, [FromQuery] string? token) =>
                Send(http, await attachments.OpenWithTokenAsync(token, http.RequestAborted)))
            .AllowAnonymous().AddEndpointFilter<DomainExceptionFilter>().RequireRateLimiting("api").WithTags("Knowledge")
            .WithSummary("Download an attachment with a download link (no other credentials).")
            .WithDescription("The token of POST /api/v1/documents/{id}/download-link. 403 when the token is invalid or expired or its user lost access, " +
                             "404 when the file was indexed again with other content (request a new link).")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
    }

    /// <summary>The server's address for absolute links: <c>ContextIndex:PublicBaseUrl</c>, else the request's scheme and host.</summary>
    public static string? BaseUrl(HttpContext http)
    {
        var configured = http.RequestServices.GetService<Infrastructure.Configuration.ContextIndexOptions>()?.PublicBaseUrl;
        if (!string.IsNullOrWhiteSpace(configured)) return configured.TrimEnd('/');
        return http.Request.Host.HasValue ? $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}" : null;
    }

    /// <summary>Streams an attachment: its media type, inline or as a download with its file name; never sniffed, never cached.</summary>
    private static IResult Send(HttpContext http, AttachmentFile file)
    {
        var headers = http.Response.Headers;
        headers[HeaderNames.XContentTypeOptions] = "nosniff";
        headers[HeaderNames.CacheControl] = "private, no-store";
        var disposition = new ContentDispositionHeaderValue(file.Inline ? "inline" : "attachment");
        disposition.SetHttpFileName(file.FileName);
        headers[HeaderNames.ContentDisposition] = disposition.ToString();
        // Images open in a sandbox without scripts; the browser's PDF viewer needs its own (it never runs the file's scripts).
        if (file.Inline && file.MediaType.StartsWith("image/", StringComparison.Ordinal))
            headers[HeaderNames.ContentSecurityPolicy] = "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; sandbox";
        return Results.Stream(file.Content, file.MediaType, enableRangeProcessing: file.Content.CanSeek);
    }
}
