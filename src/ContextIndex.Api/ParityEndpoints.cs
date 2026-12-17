// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Knowledge.Projects;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>The language of the interface and of the caller's notifications (en, de, fr, es, it, pt, tr, el, ar).</summary>
public sealed record SetLanguageRequest(string Language);

/// <summary>
/// Endpoints for actions of the user interface that had none (docs/CLI-API-PARITY.md): embedding profile delete, test (the Hardware tab's
/// "Load now"), re-embedding and usage, verifying a model's files, the chat model event log, live model usage, the sub-project structure of
/// a project and the interface language. Same services and audit entries as the pages.
/// </summary>
public static class ParityEndpoints
{
    public static IEndpointRouteBuilder MapParityApi(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Administration").WithProblemResponses();

        admin.MapGet("/embedding-profiles/usage", async (HttpContext http, EmbeddingProfileAdministration service) =>
                Results.Ok(await service.GetUsageAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Every embedding profile with its projects, chunks and the chunks still lacking vectors of its model (the embedding progress).")
            .Produces<IReadOnlyList<EmbeddingProfileUsage>>();
        admin.MapDelete("/embedding-profiles/{id}", async (HttpContext http, EmbeddingProfileAdministration service, string id) =>
            {
                await service.DeleteAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("embedding-profile.deleted")
            .WithSummary("Delete an embedding profile; its projects use the default profile, its hardware choice is forgotten (audited). Stored vectors stay until maintenance removes unused ones.")
            .Produces(StatusCodes.Status204NoContent);
        admin.MapPost("/embedding-profiles/{id}/test", async (HttpContext http, EmbeddingProfileAdministration service, string id) =>
                Results.Ok(await service.TestAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("embedding-profile.tested")
            .WithSummary("Embed a test sentence with the profile's provider and report the outcome and the vector length (loads a local model; audited).")
            .Produces<EmbeddingProfileTestResult>();
        admin.MapPost("/embedding-profiles/{id}/reembed", async (HttpContext http, EmbeddingProfileAdministration service, string id) =>
                Results.Ok(await service.ReembedAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("embedding-profile.reembed-queued")
            .WithSummary("Queue an indexing run for every project of the profile that has chunks without its vectors (audited).")
            .Produces<EmbeddingProfileReembedResult>();
        admin.MapPost("/models/{id}/verify", async (HttpContext http, EmbeddingProfileAdministration service, string id) =>
                Results.Ok(await service.VerifyModelAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("model.verified")
            .WithSummary("Verify the files of an installed embedding model (catalog or Hugging Face) against their hashes (audited with the result).")
            .Produces<EmbeddingModelVerification>();
        admin.MapGet("/chat/model-events", async (HttpContext http, ChatAdministrationService service, string? model, string? kind, DateTimeOffset? from,
                DateTimeOffset? to, int? page, int? pageSize) =>
                Results.Ok(await service.ListModelEventsAsync(await http.GetAccessScopeAsync(), new ModelEventQuery
                {
                    Model = model, Kind = kind, From = from, To = to, Page = Math.Max(1, page ?? 1), PageSize = Math.Clamp(pageSize ?? 50, 1, 500),
                }, http.RequestAborted)))
            .WithTags("Chat administration")
            .WithSummary("The stored chat model events (loads, unloads, failures, placement), newest first, filtered by model, kind and time (Administration → AI models → Events).")
            .Produces<ModelEventPage>();
        admin.MapGet("/live-usage", async (HttpContext http, ModelLiveUsageService service) =>
                Results.Ok((await service.GetAsync(null, http.RequestAborted)).VisibleTo(await http.GetAccessScopeAsync())))
            .WithSummary("Live use of the models: per embedding profile and chat model where it runs (CPU, GPU, server), whether it is loaded, indexing and searching now, and the process's CPU and memory.")
            .Produces<LiveUsageSnapshot>();

        var read = app.MapGroup("/api/v1").RequireAuthorization(Policies.KnowledgeRead).AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<QueryArrayLimitFilter>()
            .RequireRateLimiting("api").WithTags("Knowledge").WithProblemResponses();
        read.MapGet("/projects/{projectId}/structure", async (HttpContext http, ProjectStructureService structure, string projectId, int? depth, bool? includePackages,
                int? maxNodes) =>
                Results.Ok(await structure.GetAsync(await http.GetAccessScopeAsync(), new ProjectStructureRequest
                {
                    ProjectId = projectId, Depth = depth, IncludePackages = includePackages ?? false, MaxNodes = maxNodes,
                }, http.RequestAborted)))
            .WithSummary("Sub-projects of a project (solutions, packages, modules) with their dependencies, entry points and test projects, and the folder tree.")
            .WithDescription("depth: folder tree depth (default 2, 0 omits it, at most 4); includePackages=true lists external packages; maxNodes (default 200, at most 1000).")
            .Produces<ProjectStructureResponse>();

        var account = app.MapGroup("/api/v1/account").RequireAuthorization(Policies.Write).AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>()
            .WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Account").WithProblemResponses();
        account.MapPut("/language", async (HttpContext http, MyNotificationsService notifications, SetLanguageRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (string.IsNullOrEmpty(scope.UserId) || scope.UserId == "local") throw new Core.Security.AccessDeniedException(Core.Text.ServiceMessages.NtfSignInRequired);
                var language = (request.Language ?? "").Trim().ToLowerInvariant();
                if (!MyNotificationsService.Languages.Contains(language))
                    throw ValidationException.For("language", "Use one of: " + string.Join(", ", MyNotificationsService.Languages) + ".");
                await notifications.SetLanguageAsync(scope.UserId, language, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("user.language-changed")
            .WithSummary("Set the caller's language of the interface and of their notifications (audited). The browser keeps its own language cookie.")
            .Produces(StatusCodes.Status204NoContent);
        return app;
    }
}
