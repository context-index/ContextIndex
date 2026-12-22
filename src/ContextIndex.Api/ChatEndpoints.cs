// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Analytics;
using ContextIndex.Modules.Chat.Attachments;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Web;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace ContextIndex.Api;

public sealed record SecretRequest(string? Value);
public sealed record SecretsStatus(bool HuggingFaceToken, bool OpenAiApiKey);
public sealed record VerifyResult(bool Valid, string Message);
public sealed record LoadModelRequest(string Model);
public sealed record DeletedCount(int Deleted);

/// <summary>
/// AI chat under <c>/api/v1/chat</c> (signed-in browser sessions of the conversation's owner; API keys and OAuth tokens are read-only and cannot
/// chat) and model administration under <c>/api/v1/admin/chat</c> (interactive administrators only, re-checked per request; never API keys or
/// MCP tokens). State changes require the CSRF header. Answers stream as server-sent events. MCP does not expose any of this.
/// </summary>
public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChatApi(this IEndpointRouteBuilder app)
    {
        var chat = app.MapGroup("/api/v1/chat").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Chat").WithProblemResponses();

        chat.MapGet("/status", async (HttpContext http, ChatService service) => Results.Ok(await service.GetStatusAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Whether the chat is enabled, the selectable models (with availability, resource warnings and load state), defaults and retention.")
            .Produces<ChatStatus>();

        chat.MapGet("/models/states", async (HttpContext http, ChatService service) =>
                Results.Ok(await service.GetModelStatesAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Live state of the selectable models: loaded, loading or not, running and waiting answers, parallel chats (models the runtime has " +
                         "not seen yet are not loaded).")
            .Produces<IReadOnlyDictionary<string, ModelLoadState>>();

        chat.MapGet("/conversations", async (HttpContext http, ChatService service) =>
                Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The caller's conversations, most recently updated first (conversations are private to their owner).")
            .Produces<IReadOnlyList<ChatConversationSummary>>();

        chat.MapPost("/conversations", async (HttpContext http, ChatService service, CreateConversationRequest request) =>
            {
                var created = await service.CreateAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted);
                return Results.Created($"/api/v1/chat/conversations/{created.Conversation.Id}", created);
            })
            .Audited("chat.conversation-created").WithSummary("Create a conversation with a scope (project: one project, projects: several, all: every readable project), the answer modes " +
                         "(projectSearch, webSearch; null = the administrator's defaults), an optional (activated) model and options within the administrator's limits.")
            .Produces<ChatConversationDetails>(StatusCodes.Status201Created);

        chat.MapGet("/conversations/{id:guid}", async (HttpContext http, ChatService service, Guid id) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("A conversation with its messages, evidence and validated citations. Evidence of projects the caller can no longer read is hidden.")
            .Produces<ChatConversationDetails>();

        chat.MapPatch("/conversations/{id:guid}", async (HttpContext http, ChatService service, Guid id, UpdateConversationRequest request) =>
                Results.Ok(await service.UpdateAsync(await http.GetAccessScopeAsync(), id, request, http.RequestAborted)))
            .Audited("chat.conversation-updated").WithSummary("Rename a conversation or change its model, scope, answer modes (projectSearch, webSearch) or generation options " +
                         "(null fields are unchanged; an empty model selects the default; the chosen model is preselected for the caller's next conversation).")
            .Produces<ChatConversationDetails>();

        chat.MapDelete("/conversations/{id:guid}", async (HttpContext http, ChatService service, Guid id) =>
            {
                await service.DeleteAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.conversation-deleted").WithSummary("Delete a conversation with all its messages.").Produces(StatusCodes.Status204NoContent);

        chat.MapDelete("/conversations", async (HttpContext http, ChatService service) =>
                Results.Ok(new DeletedCount(await service.DeleteAllAsync(await http.GetAccessScopeAsync(), http.RequestAborted))))
            .Audited("chat.conversations-deleted").WithSummary("Delete all conversations of the caller.").Produces<DeletedCount>();

        chat.MapPost("/conversations/{id:guid}/messages", async (HttpContext http, ChatService service, Guid id, AskRequest request,
                IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> json) =>
            {
                var scope = await http.GetAccessScopeAsync();
                // Validation, scope and model checks happen before the first event: failures are ordinary problem responses.
                var stream = service.AskAsync(scope, id, request, http.RequestAborted);
                await using var events = stream.GetAsyncEnumerator(http.RequestAborted);
                var first = await events.MoveNextAsync() ? events.Current : null;
                http.Response.ContentType = "text/event-stream";
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Headers["X-Accel-Buffering"] = "no";
                var connected = true;
                async Task WriteAsync(ChatStreamEvent item)
                {
                    if (!connected) return;
                    try
                    {
                        await http.Response.WriteAsync($"event: {item.Type}\ndata: {JsonSerializer.Serialize(item, json.Value.SerializerOptions)}\n\n", CancellationToken.None);
                        await http.Response.Body.FlushAsync(CancellationToken.None);
                    }
                    catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
                    {
                        // The client went away: keep draining so the (stopped) answer is still stored.
                        connected = false;
                    }
                }
                if (first is not null) await WriteAsync(first);
                while (await events.MoveNextAsync()) await WriteAsync(events.Current);
                return Results.Empty;
            })
            .Audited("chat.question-asked").WithSummary("Ask a question (or regenerate=true: replace the last answer); the answer streams as server-sent events " +
                         "(started, tool, evidence, web, queued, generating, reasoning, token, consent-required, done | error).")
            .WithDescription("Each SSE event carries a JSON ChatStreamEvent. The question is stored first; the answer is stored when the stream ends " +
                             "(also when the client disconnects or stops it: status stopped). uiLanguage (optional, two-letter code) is the language for " +
                             "short or ambiguous questions; a language the user asks for is kept for the conversation. With projectSearch the read-only " +
                             "project tools add project data ([D1], ...: projects in scope, statistics, entities, files, excerpts; tool events). With " +
                             "showReasoning, models that reason stream their thinking as reasoning events (never part of the answer). What the answer uses follows the conversation: general chat " +
                             "(always), projectSearch (project passages [P1], [P2], ...), webSearch (web results [W1], ... - only while an administrator enabled " +
                             "web search) and memory notes ([M1], [M2]). Citations are validated against what was given to the model; unknown ids are listed as " +
                             "invalidCitations. The final message carries attribution: the origin of every paragraph (project, web, memory, model, mixed) " +
                             "with projects and domains, and a summary. Without projectSearch, a question about the user's own projects is not " +
                             "given to the model: the stream ends with a consent-required event (an access request listing the readable projects " +
                             "and what would be read) and done; after POST .../messages/{messageId}/consent, consentMessageId answers it. " +
                             "Errors before the stream starts are problem responses " +
                             "(404 unknown conversation, 409 disabled chat / unavailable model / a generation already running, 400 invalid question).")
            .Produces<ChatStreamEvent>(StatusCodes.Status200OK, "text/event-stream")
            .ProducesProblem(StatusCodes.Status409Conflict);

        chat.MapGet("/conversations/{id:guid}/attachments", async (HttpContext http, ChatAttachmentService service, Guid id) =>
                Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("The attachments of a conversation, oldest first: waiting for the next question (messageId null) or sent with one. Never their content.")
            .Produces<IReadOnlyList<ChatAttachment>>();

        chat.MapPost("/conversations/{id:guid}/attachments", async (HttpContext http, ChatAttachmentService service, ChatOptions options, Guid id) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var (name, content) = await ReadUploadAsync(http, options.MaxAttachmentBytes);
                var added = await service.AddAsync(scope, id, name, content, http.RequestAborted);
                return Results.Created($"/api/v1/chat/conversations/{id}/attachments", added);
            })
            .Audited("chat.attachment-added").WithSummary("Attach an image or a file (multipart/form-data, one file) to the next question; the type is decided " +
                         "by the content. Needs an active plugin of the extension point chat-attachments.")
            .Accepts<IFormFile>("multipart/form-data").Produces<ChatAttachment>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);

        chat.MapDelete("/conversations/{id:guid}/attachments/{attachmentId:guid}", async (HttpContext http, ChatAttachmentService service, Guid id, Guid attachmentId) =>
            {
                await service.RemoveAsync(await http.GetAccessScopeAsync(), id, attachmentId, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.attachment-removed").WithSummary("Remove an attachment that was not sent yet (sent ones are deleted with their conversation).")
            .Produces(StatusCodes.Status204NoContent);

        chat.MapPost("/conversations/{id:guid}/stop", async (HttpContext http, ChatService service, Guid id) =>
            {
                await service.StopAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.answer-stopped").WithSummary("Stop the answer that is being generated (the partial answer is stored with status stopped).")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status409Conflict);

        chat.MapPost("/conversations/{id:guid}/viewed", async (HttpContext http, ChatService service, Guid id) =>
            {
                await service.MarkViewedAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .WithSummary("Mark the conversation as seen: its last answer is no longer unseen (the conversation list and the chat badge follow).")
            .Produces(StatusCodes.Status204NoContent);

        chat.MapGet("/conversations/{id:guid}/memory", async (HttpContext http, ChatService service, Guid id) =>
                Results.Ok(await service.GetMemoryAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("The conversation's memory notes (Markdown) and whether they are given to the model.").Produces<ChatMemoryView>();

        chat.MapPut("/conversations/{id:guid}/memory", async (HttpContext http, ChatService service, Guid id, UpdateMemoryRequest request) =>
                Results.Ok(await service.UpdateMemoryAsync(await http.GetAccessScopeAsync(), id, request, http.RequestAborted)))
            .Audited("chat.memory-updated").WithSummary("Switch the conversation's memory on or off and/or replace its Markdown (an empty text clears it). Secret-like values are " +
                         "replaced before saving (redacted=true in the response); at most 20,000 characters.")
            .Produces<ChatMemoryView>().ProducesProblem(StatusCodes.Status409Conflict);

        chat.MapGet("/conversations/{id:guid}/memory.md", async (HttpContext http, ChatService service, Guid id) =>
            {
                var memory = await service.GetMemoryAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.File(System.Text.Encoding.UTF8.GetBytes(memory.Memory), "text/markdown; charset=utf-8", $"chat-memory-{id:N}.md");
            })
            .Audited("chat.memory-exported").WithSummary("Export the conversation's memory as a Markdown file.").Produces<string>(StatusCodes.Status200OK, "text/markdown");

        chat.MapPost("/conversations/{id:guid}/messages/{messageId:long}/memory-proposal", async (HttpContext http, ChatService service, Guid id, long messageId) =>
                Results.Ok(await service.AcceptMemoryProposalAsync(await http.GetAccessScopeAsync(), id, messageId, http.RequestAborted)))
            .Audited("chat.memory-proposal-accepted").WithSummary("Accept the note an answer proposes for the memory (after a question like 'remember that ...'): it is appended and the memory is switched on.")
            .Produces<ChatMemoryView>();

        chat.MapDelete("/conversations/{id:guid}/messages/{messageId:long}/memory-proposal", async (HttpContext http, ChatService service, Guid id, long messageId) =>
            {
                await service.DismissMemoryProposalAsync(await http.GetAccessScopeAsync(), id, messageId, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.memory-proposal-dismissed").WithSummary("Dismiss a proposed memory note (nothing is stored).").Produces(StatusCodes.Status204NoContent);

        chat.MapPost("/conversations/{id:guid}/messages/{messageId:long}/consent", async (HttpContext http, ChatService service, Guid id, long messageId,
                ChatConsentRequest request) =>
                Results.Ok(await service.ResolveConsentAsync(await http.GetAccessScopeAsync(), id, messageId, request, http.RequestAborted)))
            .Audited("chat.consent-granted").WithSummary("Allow (allow=true; projectIds: some of the listed projects, null or empty = all readable projects; once=true: for this answer " +
                         "only, not remembered) or decline an open access request ('consent-required'). Allowing re-checks the permissions and switches " +
                         "the conversation to 'My projects' with that scope (allowing once leaves the conversation's scope unchanged); then answer the " +
                         "question again with consentMessageId on POST .../messages.")
            .Produces<ChatConversationDetails>().ProducesProblem(StatusCodes.Status404NotFound);

        chat.MapPut("/conversations/{id:guid}/messages/{messageId:long}/feedback", async (HttpContext http, ChatService service, Guid id, long messageId,
                ChatFeedbackRequest request) =>
                Results.Ok(await service.SetFeedbackAsync(await http.GetAccessScopeAsync(), id, messageId, request, http.RequestAborted)))
            .Audited("chat.feedback-saved").WithSummary("Rate an answer as helpful ('up') or not helpful ('down'); an empty value removes the rating.")
            .Produces<ChatMessageView>().ProducesProblem(StatusCodes.Status400BadRequest);

        chat.MapGet("/memory", async (HttpContext http, ChatService service) =>
                Results.Ok(await service.GetUserMemoryAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The caller's memory for all conversations (only used while an administrator allows user memory).").Produces<ChatMemoryView>();

        chat.MapPut("/memory", async (HttpContext http, ChatService service, UpdateMemoryRequest request) =>
                Results.Ok(await service.UpdateUserMemoryAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("chat.memory-updated", "user memory").WithSummary("Switch the caller's memory for all conversations on or off and/or replace its Markdown (redacted, at most 20,000 characters).")
            .Produces<ChatMemoryView>().ProducesProblem(StatusCodes.Status409Conflict);

        chat.MapGet("/memory.md", async (HttpContext http, ChatService service) =>
            {
                var memory = await service.GetUserMemoryAsync(await http.GetAccessScopeAsync(), http.RequestAborted);
                return Results.File(System.Text.Encoding.UTF8.GetBytes(memory.Memory), "text/markdown; charset=utf-8", "chat-memory.md");
            })
            .Audited("chat.memory-exported", "user memory").WithSummary("Export the caller's memory for all conversations as a Markdown file.").Produces<string>(StatusCodes.Status200OK, "text/markdown");

        chat.MapGet("/usage", async (HttpContext http, ChatAnalyticsService analytics, [FromQuery] string? range, [FromQuery] string? model,
                [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to) =>
                Results.Ok(await analytics.GetAsync(await http.GetAccessScopeAsync(), new ChatUsageQuery { Range = range, From = from, To = to, Model = model, OwnOnly = true }, http.RequestAborted)))
            .WithSummary("The caller's own chat usage (conversations, questions, tokens, tokens per second, latency, errors, ratings, tool calls, web searches) per model and day.")
            .Produces<ChatUsageReport>();

        chat.MapGet("/usage.csv", async (HttpContext http, ChatAnalyticsService analytics, [FromQuery] string? range, [FromQuery] string? model,
                [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var rows = await analytics.ExportAsync(scope, new ChatUsageQuery { Range = range, From = from, To = to, Model = model, OwnOnly = true }, http.RequestAborted);
                return Results.File(System.Text.Encoding.UTF8.GetBytes(ChatAnalyticsService.ToCsv(rows, _ => scope.DisplayName)), "text/csv; charset=utf-8", "my-chat-usage.csv");
            })
            .Audited("chat.usage-exported").WithSummary("The caller's own chat usage per day and model as CSV (no question or answer text).").Produces<string>(StatusCodes.Status200OK, "text/csv");

        MapAdministration(app);
        return app;
    }

    private static void MapAdministration(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/chat").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Chat administration")
            .WithProblemResponses();

        admin.MapGet("/models", async (HttpContext http, ChatAdministrationService service) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Catalog (pinned repositories, revisions, SHA-256, licenses, memory estimates, compatibility), installed models, downloads, runtime health and settings.")
            .Produces<ChatModelsOverview>();

        admin.MapGet("/users/{user}", async (HttpContext http, Modules.Chat.Conversations.ChatAccountDeletion service,
                Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> manager, string user) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), await IdentityEndpoints.ResolveUserIdAsync(manager, user), http.RequestAborted)))
            .WithSummary("How many conversations a user has (the number only, never titles or text): deleting the account deletes them with it.")
            .Produces<Modules.Chat.Conversations.ChatUserData>();

        admin.MapGet("/health", async (HttpContext http, ChatAdministrationService service) =>
                Results.Ok(await service.GetHealthAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Shared runtime: running and queued generations, loaded model, native library, last throughput and errors per provider.")
            .Produces<ChatRuntimeHealth>();

        admin.MapPost("/gpu/retry", async (HttpContext http, ChatAdministrationService service) =>
                Results.Ok(await service.RetryGpuAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("chat.gpu-retried").WithSummary("Retry GPU: forget a remembered GPU failure (failed initialization, failed or slower self-test, device lost) and probe the " +
                         "Vulkan devices again; the next model load plans again (audited).")
            .Produces<AccelerationStatus>();

        admin.MapPut("/settings", async (HttpContext http, ChatAdministrationService service, SaveChatSettingsRequest request) =>
                Results.Ok(await service.SaveSettingsAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("chat.settings-changed", "chat").WithSummary("Enable the chat; default, activated and per-project models; generation defaults and per-conversation limits, context, CPU/GPU, " +
                         "concurrency, queue, timeout, retention, memory, web search and endpoint settings (audited). Allowing remote endpoints requires " +
                         "remoteEndpointsConsent=true; allowing plain HTTP to endpoints in the private network (allowPrivateNetworkHttp) requires " +
                         "privateNetworkHttpConsent=true; enabling web search requires webSearchConsent=true.")
            .WithDescription("settings.retentionDays: 0 (the default) keeps conversations until their user deletes them. Turning their automatic deletion on, or " +
                             "shortening it, needs the second confirmation confirmConversationCleanup=true (without it: 400 on RetentionDays); the change and every " +
                             "cleanup are audited.")
            .Produces<ChatSettings>();

        admin.MapPost("/downloads/resolve", async (HttpContext http, ChatAdministrationService service, ChatModelDownloadRequest request) =>
                Results.Ok(await service.ResolveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .WithSummary("Resolve a catalog id, repository file or Hugging Face link to the pinned commit, size, SHA-256 and license (shown before the license acceptance).")
            .Produces<ResolvedChatDownload>();

        admin.MapGet("/downloads", (ChatModelDownloadService downloads) => Results.Ok(downloads.List()))
            .WithSummary("Running, paused (resumable), failed and completed downloads.").Produces<IReadOnlyList<ChatDownloadProgress>>();

        admin.MapPost("/downloads", async (HttpContext http, ChatAdministrationService service, ChatModelDownloadRequest request) =>
            {
                var started = await service.StartDownloadAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted);
                return Results.Accepted("/api/v1/admin/chat/downloads", started);
            })
            .Audited("chat.model-download-started").WithSummary("Start or resume a download (licenseAccepted=true required; audited). HTTPS from Hugging Face only, SHA-256 verified, atomic installation.")
            .Produces<ChatDownloadProgress>(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapDelete("/downloads/{modelId}", async (HttpContext http, ChatAdministrationService service, string modelId, [FromQuery] bool? discard) =>
            {
                await service.CancelDownloadAsync(await http.GetAccessScopeAsync(), modelId, discard ?? false);
                return Results.NoContent();
            })
            .Audited("chat.model-download-cancelled").WithSummary("Cancel a download (the partial file is kept for a resume) or discard it (discard=true).").Produces(StatusCodes.Status204NoContent);

        admin.MapDelete("/models/{modelId}", async (HttpContext http, ChatAdministrationService service, string modelId) =>
            {
                await service.DeleteModelAsync(await http.GetAccessScopeAsync(), modelId);
                return Results.NoContent();
            })
            .Audited("chat.model-deleted").WithSummary("Remove an installed model (unloaded first; refused while it generates).").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/models/{modelId}/verify", async (HttpContext http, ChatAdministrationService service, string modelId) =>
            {
                var (valid, message) = await service.VerifyModelAsync(await http.GetAccessScopeAsync(), modelId, http.RequestAborted);
                return Results.Ok(new VerifyResult(valid, message));
            })
            .Audited("chat.model-verified").WithSummary("Compute the SHA-256 of an installed model; a manually copied catalog file becomes a verified installation.").Produces<VerifyResult>();

        admin.MapPut("/models/{model}/device", async (HttpContext http, ChatAdministrationService service, string model, SetModelDeviceRequest request) =>
                Results.Ok(await service.SetModelDeviceAsync(await http.GetAccessScopeAsync(), Uri.UnescapeDataString(model), request, http.RequestAborted)))
            .Audited("chat.model-device-pinned").WithSummary("Set one model's own device: null (automatic: the default GPU for all models), \"cpu\" or \"gpu:<stable id>\" of a detected, usable GPU. " +
                         "Only this model's device changes (its other settings and every other setting stay as stored, also under a concurrent settings " +
                         "save). Validated and audited (chat.model-device-pinned). A loaded model keeps its device until Reload (or its next idle use); " +
                         "applies says when it takes effect.")
            .Produces<ModelDeviceResult>();

        admin.MapGet("/runtime", async (HttpContext http, ChatAdministrationService service) =>
                Results.Ok(await service.GetRuntimeStatusAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Live state of the shared runtime: generations and queue (all models and per model), loaded models with state, device and layers, " +
                         "memory (reserved, budget, video memory), parallel chats, tokens per second now and last, uptime and idle time, the idle unload " +
                         "time, energy saving with the server time zone and the next schedule, the machine's CPU and GPU load, and each model's recent events.")
            .Produces<ChatRuntimeStatus>();

        admin.MapPost("/runtime/load", async (HttpContext http, ChatAdministrationService service, LoadModelRequest request) =>
                Results.Ok(await service.LoadAsync(await http.GetAccessScopeAsync(), request.Model, http.RequestAborted)))
            .Audited("chat.model-loaded").WithSummary("Load a model into memory ahead of the first question, next to the models already loaded (within the number of loaded models and the " +
                         "memory budget; idle models may be unloaded to make room). Audited.").Produces<BackendStatus>();

        admin.MapPost("/runtime/reload", async (HttpContext http, ChatAdministrationService service, LoadModelRequest request) =>
            {
                await service.ReloadAsync(await http.GetAccessScopeAsync(), request.Model, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.model-reloaded").WithSummary("Load a model again (new settings, a fresh GPU plan); refused with 409 while it generates. Audited.").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/runtime/eject", async (HttpContext http, ChatAdministrationService service, EjectModelRequest request) =>
                Results.Ok(await service.EjectAsync(await http.GetAccessScopeAsync(), request)))
            .Audited("chat.model-unloaded").WithSummary("Unload one model. It waits for the model's running answers (new questions wait and load it again when automatic loading allows it); " +
                         "force=true stops them at once with a clear message. Audited.").Produces<EjectResult>();

        admin.MapPost("/runtime/cancel-load", async (HttpContext http, ChatAdministrationService service, LoadModelRequest request) =>
                Results.Ok(await service.CancelLoadAsync(await http.GetAccessScopeAsync(), request.Model)))
            .Audited("chat.model-load-cancelled").WithSummary("Cancel a model's load in progress (also one waiting for room or for another load): llama.cpp stops loading within a moment, " +
                         "the memory it took is released and the model is left not loaded; questions that waited for it end with model-load-cancelled. Waits up to 15 s " +
                         "for the load to stop (stopped, stopMilliseconds). 409 when the model is not loading. Audited.").Produces<CancelLoadResult>();

        admin.MapPost("/runtime/unload", async (HttpContext http, ChatAdministrationService service) =>
            {
                await service.UnloadAsync(await http.GetAccessScopeAsync());
                return Results.NoContent();
            })
            .Audited("chat.model-unloaded", "all models").WithSummary("Unload every loaded model (each waits for its running answers).").Produces(StatusCodes.Status204NoContent);

        admin.MapGet("/huggingface/search", async (HttpContext http, ChatAdministrationService service, [FromQuery] string q) =>
                Results.Ok(await service.SearchAsync(await http.GetAccessScopeAsync(), q, http.RequestAborted)))
            .WithSummary("Search Hugging Face for GGUF repositories (one outbound HTTPS request).").Produces<IReadOnlyList<HfRepositoryHit>>();

        admin.MapGet("/huggingface/models", async (HttpContext http, ChatAdministrationService service, [FromQuery] string q, [FromQuery] string? sort,
                [FromQuery] double? minParams, [FromQuery] double? maxParams, [FromQuery] string? quantization, [FromQuery] bool? fitsInMemory,
                [FromQuery] long? maxFileBytes, [FromQuery] bool? permissiveOnly, [FromQuery] string? language, [FromQuery] string? task) =>
                Results.Ok(await service.SearchAsync(await http.GetAccessScopeAsync(), new HfSearchRequest
                {
                    Query = q, Sort = sort ?? "downloads", MinParametersB = minParams, MaxParametersB = maxParams, Quantization = quantization,
                    FitsInMemory = fitsInMemory == true, MaxFileBytes = maxFileBytes, PermissiveOnly = permissiveOnly == true, Language = language, Task = task ?? "chat",
                }, http.RequestAborted)))
            .WithSummary("Search Hugging Face for GGUF models with filters: parameters (billions), quantization, file size, fits into this machine's memory, " +
                         "permissive license, language, chat/instruct task; sort by downloads, likes, updated or trending (one outbound HTTPS request).")
            .Produces<HfSearchResult>();

        admin.MapPost("/web-search/test", async (HttpContext http, ChatAdministrationService service, WebSearchSettings settings) =>
                Results.Ok(await service.TestWebSearchAsync(await http.GetAccessScopeAsync(), settings, http.RequestAborted)))
            .Audited("chat.web-search-tested").WithSummary("Test the web search provider with the query \"test\" (the settings need not be saved): JSON format disabled, rate limited, unreachable or the number of results.")
            .Produces<WebSearchTestResult>();

        admin.MapGet("/analytics", async (HttpContext http, ChatAnalyticsService analytics, [FromQuery] string? range, [FromQuery] string? userId, [FromQuery] string? model, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to) =>
                Results.Ok(await analytics.GetAsync(await http.GetAccessScopeAsync(), new ChatUsageQuery { Range = range, From = from, To = to, UserId = userId, Model = model }, http.RequestAborted)))
            .WithSummary("Chat analytics of all users: totals, per user, per model and per day (no question or answer text).").Produces<ChatUsageReport>();

        admin.MapGet("/analytics.csv", async (HttpContext http, ChatAnalyticsService analytics, [FromQuery] string? range, [FromQuery] string? userId, [FromQuery] string? model, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to) =>
            {
                var rows = await analytics.ExportAsync(await http.GetAccessScopeAsync(), new ChatUsageQuery { Range = range, From = from, To = to, UserId = userId, Model = model }, http.RequestAborted);
                return Results.File(System.Text.Encoding.UTF8.GetBytes(ChatAnalyticsService.ToCsv(rows)), "text/csv; charset=utf-8", "chat-usage.csv");
            })
            .Audited("chat.analytics-exported").WithSummary("Chat usage per day, user and model as CSV.").Produces<string>(StatusCodes.Status200OK, "text/csv");

        admin.MapGet("/huggingface/repository", async (HttpContext http, ChatAdministrationService service, [FromQuery] string repository,
                [FromQuery] string? revision) =>
                Results.Ok(await service.GetRepositoryAsync(await http.GetAccessScopeAsync(), repository, revision, http.RequestAborted)))
            .WithSummary("A repository's commit, license, gating and GGUF files with sizes and SHA-256 (split and projector files are marked unsupported).")
            .Produces<HfRepository>();

        admin.MapGet("/secrets", async (IChatSecretStore secrets, HttpContext http) =>
                Results.Ok(new SecretsStatus(await secrets.HasAsync(ChatSecrets.HuggingFaceToken, http.RequestAborted),
                    await secrets.HasAsync(ChatSecrets.OpenAiApiKey, http.RequestAborted))))
            .WithSummary("Which secrets are stored (values are never returned).").Produces<SecretsStatus>();

        admin.MapPut("/secrets/{name}", async (HttpContext http, ChatAdministrationService service, string name, SecretRequest request) =>
            {
                await service.SetSecretAsync(await http.GetAccessScopeAsync(), name, request.Value, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.secret-stored").WithSummary("Store a secret (huggingface-token for gated repositories; openai-api-key for the OpenAI-compatible endpoint), encrypted; audited without the value.")
            .Produces(StatusCodes.Status204NoContent);

        admin.MapDelete("/secrets/{name}", async (HttpContext http, ChatAdministrationService service, string name) =>
            {
                await service.SetSecretAsync(await http.GetAccessScopeAsync(), name, null, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("chat.secret-removed").WithSummary("Remove a stored secret.").Produces(StatusCodes.Status204NoContent);
    }

    /// <summary>
    /// The first file of a multipart upload, read up to one byte over the limit. A body without one, too large or broken gives no more than
    /// that: <see cref="ChatAttachmentService.AddAsync"/> refuses it like every other upload.
    /// </summary>
    private static async Task<(string? Name, byte[] Content)> ReadUploadAsync(HttpContext http, long maxBytes)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size) size.MaxRequestBodySize = maxBytes + 64 * 1024;
        using var content = new MemoryStream();
        string? name = null;
        try
        {
            if (MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var type) && type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
                && HeaderUtilities.RemoveQuotes(type.Boundary).Value is { Length: > 0 and <= 200 } boundary)
            {
                var reader = new MultipartReader(boundary, http.Request.Body);
                while (await reader.ReadNextSectionAsync(http.RequestAborted) is { } section)
                {
                    if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                        || !(disposition.FileName.HasValue || disposition.FileNameStar.HasValue)) continue;
                    name = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                    var buffer = new byte[81920];
                    int read;
                    while (content.Length <= maxBytes && (read = await section.Body.ReadAsync(buffer, http.RequestAborted)) > 0) content.Write(buffer, 0, read);
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            return (name, []);
        }
        return (name, content.ToArray());
    }
}
