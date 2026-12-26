// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Portability;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace ContextIndex.Api;

/// <summary>Project export and import (bundles), administrators only.</summary>
internal static class ProjectBundleEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var bundles = api.MapGroup("/manage").RequireAuthorization(Policies.Administrator).WithTags("Project management");
        bundles.MapGet("/projects/{id}/export", async (HttpContext http, ProjectPortabilityService portability, string id) =>
                await RunAsync(async () =>
                {
                    var export = await portability.ExportAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                    http.Response.OnCompleted(() =>
                    {
                        export.Dispose();
                        return Task.CompletedTask;
                    });
                    var stream = new FileStream(export.File, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.Asynchronous);
                    return Results.File(stream, "application/zip", export.FileName);
                }))
            .Audited("project.exported")
            .WithSummary("Download a project as a bundle: its indexed documents and vectors (a SQLite file) and a manifest with the embedding model and source folders.")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip");
        bundles.MapPost("/project-bundles/inspect", async (HttpContext http, ProjectPortabilityService portability) =>
                await RunAsync(async () => await UploadAsync(http, portability, async (scope, file, options) =>
                    Results.Ok(await portability.InspectAsync(scope, file, options, http.RequestAborted)))))
            .Audited("project.import-checked")
            .WithMetadata(new RequestSizeLimitAttribute(ProjectBundleFile.MaxBytes)).DisableAntiforgery()
            .WithSummary("Check a project bundle without importing it: multipart/form-data with the bundle file and optionally projectId and folder=name=path fields.")
            .Accepts<IFormFile>("multipart/form-data").Produces<ProjectImportPlan>();
        bundles.MapPost("/project-bundles/import", async (HttpContext http, ProjectPortabilityService portability) =>
                await RunAsync(async () => await UploadAsync(http, portability, async (scope, file, options) =>
                {
                    var result = await portability.ImportAsync(scope, file, options, http.RequestAborted);
                    return Results.Created($"/api/v1/manage/projects/{Uri.EscapeDataString(result.ProjectId)}", result);
                })))
            .Audited("project.imported")
            .WithMetadata(new RequestSizeLimitAttribute(ProjectBundleFile.MaxBytes)).DisableAntiforgery()
            .WithSummary("Import a project bundle: multipart/form-data with the bundle file, optionally projectId, reembed=true and one folder=name=path field per " +
                         "source folder of this server. Folders without a path are imported disabled.")
            .Accepts<IFormFile>("multipart/form-data").Produces<ProjectImportResult>(StatusCodes.Status201Created);
    }

    private static async Task<IResult> RunAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ProjectBundleException ex)
        {
            var status = ex.Code is ProjectBundleException.NotImportable or ProjectBundleException.NotExportable
                ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
            return Results.Problem(ex.Message, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
    }

    /// <summary>Streams the uploaded bundle into a working folder (never buffered in memory) and reads the text fields.</summary>
    private static async Task<IResult> UploadAsync(HttpContext http, ProjectPortabilityService portability,
        Func<AccessScope, string, ProjectImportOptions, Task<IResult>> use)
    {
        if (!MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var type) || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 and <= 200 } boundary)
            throw new ProjectBundleException(ProjectBundleException.Invalid, "Send the bundle as multipart/form-data.");
        var scope = await http.GetAccessScopeAsync();
        var directory = portability.CreateWorkingDirectory();
        try
        {
            var bundle = Path.Combine(directory, "upload.zip");
            var received = false;
            string? projectId = null;
            var reembed = false;
            var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var reader = new MultipartReader(boundary, http.Request.Body);
            while (await reader.ReadNextSectionAsync(http.RequestAborted) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)) continue;
                if (disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
                {
                    if (received) throw new ProjectBundleException(ProjectBundleException.Invalid, "Send one bundle file.");
                    received = true;
                    await using var file = new FileStream(bundle, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await section.Body.CopyToAsync(file, http.RequestAborted);
                    continue;
                }
                var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                var value = await ReadFieldAsync(section.Body, http.RequestAborted);
                if (string.Equals(name, "projectId", StringComparison.OrdinalIgnoreCase)) projectId = value;
                else if (string.Equals(name, "reembed", StringComparison.OrdinalIgnoreCase)) reembed = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                else if (string.Equals(name, "folder", StringComparison.OrdinalIgnoreCase) && value.IndexOf('=') is > 0 and var split)
                    folders[value[..split]] = value[(split + 1)..];
            }
            if (!received) throw new ProjectBundleException(ProjectBundleException.Invalid, "Send the bundle file.");
            return await use(scope, bundle, new ProjectImportOptions { ProjectId = projectId, Reembed = reembed, Folders = folders });
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // Still open somewhere: it stays in the data folder's portability directory.
            }
        }
    }

    private static async Task<string> ReadFieldAsync(Stream body, CancellationToken cancellationToken)
    {
        var buffer = new char[8192];
        using var reader = new StreamReader(body);
        var length = await reader.ReadBlockAsync(buffer, cancellationToken);
        if (length == buffer.Length) throw new ProjectBundleException(ProjectBundleException.Invalid, "A form field is too long.");
        return new string(buffer, 0, length).Trim();
    }
}
