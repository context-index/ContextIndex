// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>The repository details of an embedding model on Hugging Face and the compatibility check of one of its ONNX files.</summary>
public sealed record HfEmbeddingCheckResponse(HfEmbeddingRepository Repository, HfCompatibility? Check);

/// <summary>
/// Embedding models from Hugging Face under <c>/api/v1/admin/models/huggingface</c> (administrators): search, repository details with the
/// compatibility check, downloads (audited, with the license acceptance) and removal. Searches and checks contact Hugging Face only when called.
/// </summary>
public static class HfEmbeddingEndpoints
{
    public static void MapHfEmbeddingModels(this RouteGroupBuilder admin)
    {
        var hf = admin.MapGroup("/models/huggingface");
        hf.MapGet("/search", async (HfEmbeddingDownloadService service, [FromQuery] string? q, [FromQuery] string? sort, [FromQuery] string? language,
                [FromQuery] bool? multilingual, [FromQuery] bool? permissiveOnly, [FromQuery] long? maxBytes, [FromQuery] string? precision, HttpContext http) =>
                Results.Ok(await service.SearchAsync(new HfEmbeddingSearchRequest
                {
                    Query = q ?? "", Sort = sort ?? "downloads", Language = language, MultilingualOnly = multilingual == true, PermissiveOnly = permissiveOnly == true,
                    MaxBytes = maxBytes, Precision = precision,
                }, http.RequestAborted)))
            .WithSummary("Search Hugging Face for embedding models with an ONNX export (feature-extraction and sentence-similarity; two outbound HTTPS requests): " +
                         "filters for language, multilingual, permissive license, estimated size and precision; sort by downloads, likes or updated.")
            .Produces<HfEmbeddingSearchResult>();

        hf.MapGet("/repository", async (HfEmbeddingDownloadService service, [FromQuery] string repository, [FromQuery] string? revision, [FromQuery] string? file,
                HttpContext http) =>
            {
                var (details, check) = await service.CheckAsync(repository, revision, file, http.RequestAborted);
                return Results.Ok(new HfEmbeddingCheckResponse(details, check));
            })
            .WithSummary("A repository at its pinned commit (ONNX files with sizes and checksums, tokenizer, pooling, dimensions, maximum sequence length, prompts) " +
                         "and the compatibility check of one ONNX file with the built-in provider on this server (default: the recommended file).")
            .Produces<HfEmbeddingCheckResponse>();

        hf.MapGet("/downloads", (HfEmbeddingDownloadService service) => Results.Ok(service.List()))
            .WithSummary("Running, failed and paused downloads of embedding models from Hugging Face.").Produces<IReadOnlyList<HfEmbeddingDownloadProgress>>();

        hf.MapPost("/downloads", async (HttpContext http, HfEmbeddingDownloadService service, HfEmbeddingDownloadRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Accepted(value: await service.StartAsync(request, scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("model.hf-download-started")
            .WithSummary("Start (or resume) downloading an ONNX file of a Hugging Face repository as an embedding model: checked for compatibility first (refused when it " +
                         "cannot run), pinned to the commit, every file verified (SHA-256 or git SHA-1), then installed and tested with a trial inference. " +
                         "A license that is not standard permissive needs licenseAccepted=true (audited).")
            .Produces<HfEmbeddingDownloadProgress>(StatusCodes.Status202Accepted);

        hf.MapDelete("/downloads/{id}", async (HttpContext http, HfEmbeddingDownloadService service, string id, [FromQuery] bool? discard) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return await service.CancelAsync(id, discard == true, scope.DisplayName, scope.UserId)
                    ? Results.NoContent()
                    : Results.Problem(Core.Text.ServiceMessages.ChatDownloadNotFound, statusCode: StatusCodes.Status404NotFound);
            })
            .Audited("model.hf-download-cancelled")
            .WithSummary("Cancel a download (verified and partial files are kept for a resume) or, with discard=true, delete its partial files.")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);

        hf.MapGet("/installed", (HfEmbeddingDownloadService service) => Results.Ok(service.Installed()))
            .WithSummary("Embedding models installed from Hugging Face (repository, pinned commit, file, checksums, pooling, dimensions, trial inference).")
            .Produces<IReadOnlyList<HfEmbeddingManifest>>();

        hf.MapDelete("/installed/{id}", async (HttpContext http, HfEmbeddingDownloadService service, string id) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return await service.DeleteAsync(id, scope.DisplayName, scope.UserId)
                    ? Results.NoContent()
                    : Results.Problem(Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.EmbeddingModelUnknown, id), statusCode: StatusCodes.Status404NotFound);
            })
            .Audited("model.hf-deleted")
            .WithSummary("Delete an embedding model installed from Hugging Face (audited). Profiles that use it stop embedding until it is installed again; stored vectors are kept until maintenance removes unused ones.")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound);
    }
}
