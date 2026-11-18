using System.Text.Json;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ContextIndex.Api;

/// <summary>
/// Plugin administration under <c>/api/v1/admin/plugins</c>: list, approve, revoke, re-scan and re-index. Interactive
/// administrator sessions only (API keys and OAuth tokens are rejected), administrator permission re-checked from the
/// database per request, CSRF header required for state changes, dedicated rate limit and small request bodies.
/// </summary>
public static class PluginEndpoints
{
    /// <summary>Rate-limit policy of the plugin administration endpoints (defined by the web host).</summary>
    public const string RateLimitPolicy = "plugin-admin";
    public const int MaxRequestBodyBytes = 16 * 1024;

    public static IEndpointRouteBuilder MapPluginAdministration(this IEndpointRouteBuilder app)
    {
        var plugins = app.MapGroup("/api/v1/admin/plugins").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().RequireRateLimiting(RateLimitPolicy)
            // Kestrel enforces the limit while receiving; ReadBoundedJsonAsync enforces it for every server.
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBodyBytes)).WithTags("Administration").WithProblemResponses()
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        plugins.MapGet("", async (HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Discovered plugins with status, hashes, dependencies and contributions, plus all approvals.")
            .WithDescription("Statuses: blocked-by-configuration, not-approved, changed (a file differs from the approved one), approved, active, failed, requires-restart. " +
                             "Approvals come from the database (revocable) or from ContextIndex:Plugins:ApprovedSha256 (read-only).")
            .Produces<PluginOverview>();

        plugins.MapPost("/approvals", async (HttpContext http, PluginAdministrationService service) =>
                await ReadBoundedJsonAsync<ApprovePluginRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await service.ApproveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Accepts<ApprovePluginRequest>("application/json")
            .WithSummary("Approve a discovered plugin and activate it (analyzer plugins immediately; connector and embedding plugins after a restart).")
            .WithDescription("Path, SHA-256 and manifest SHA-256 must equal the values currently on disk and confirmPluginId must equal the plugin id. " +
                             "Plugins run with the permissions of ContextIndex. The approval is stored in the database and audited.")
            .Produces<PluginActionResult>();

        plugins.MapDelete("/approvals/{sha256}", async (HttpContext http, PluginAdministrationService service, string sha256) =>
                Results.Ok(await service.RevokeAsync(await http.GetAccessScopeAsync(), sha256, http.RequestAborted)))
            .WithSummary("Revoke the database approval of a plugin (by the SHA-256 of its main assembly) and deactivate it.")
            .WithDescription("Analyzer plugins are deactivated immediately (runs in progress finish); plugins contributing services stay active until a restart. " +
                             "Approvals from the configuration cannot be revoked here (409).")
            .Produces<PluginActionResult>();

        plugins.MapPost("/rescan", async (HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.RescanAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Re-scan the plugins directory, activate approved plugins that are not loaded and deactivate plugins without approval.")
            .Produces<PluginOverview>();

        plugins.MapPost("/reindex", async (HttpContext http, PluginAdministrationService service) =>
                await ReadBoundedJsonAsync<PluginReindexRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    var (request, _) => Results.Accepted("/api/v1/manage/runs",
                        await service.ReindexAllAsync(await http.GetAccessScopeAsync(), request?.FullRebuild ?? false, http.RequestAborted)),
                })
            .Accepts<PluginReindexRequest>("application/json")
            .WithSummary("Queue an indexing run for every project so files of new or removed plugin analyzers are re-analyzed.")
            .Produces<PluginReindexResult>(StatusCodes.Status202Accepted);
        return app;
    }

    /// <summary>Reads at most <see cref="MaxRequestBodyBytes"/> of JSON; larger bodies are rejected with 413 without being buffered.</summary>
    private static async Task<(T? Value, IResult? Problem)> ReadBoundedJsonAsync<T>(HttpContext http) where T : class
    {
        if (http.Request.ContentLength > MaxRequestBodyBytes) return (null, TooLarge());
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await http.Request.Body.ReadAsync(chunk, http.RequestAborted)) > 0)
        {
            if (buffer.Length + read > MaxRequestBodyBytes) return (null, TooLarge());
            buffer.Write(chunk, 0, read);
        }
        if (buffer.Length == 0) return (null, null);
        try
        {
            var options = http.RequestServices.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            return (JsonSerializer.Deserialize<T>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), options), null);
        }
        catch (JsonException)
        {
            return (null, Results.Problem("The request body is not valid JSON for this operation.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"));
        }

        static IResult TooLarge() => Results.Problem($"The request body must not exceed {MaxRequestBodyBytes} bytes.",
            statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request too large");
    }
}
