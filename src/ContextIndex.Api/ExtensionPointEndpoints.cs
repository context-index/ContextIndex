using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The generic extension points of plugin API 1.3 under <c>/api/v1/admin/extension-points</c>: the selections and licences,
/// vector space versions, project compositions, run metrics, acceleration and branding status, savings facts; the plugin catalog under
/// <c>/api/v1/admin/plugins/catalog</c>; the feature map of a project for its readers; the branding assets for every page. Administration
/// follows the rules of the plugin administration (administrator sessions, CSRF header, rate limit); every change is audited.
/// </summary>
public static class ExtensionPointEndpoints
{
    public static IEndpointRouteBuilder MapExtensionPoints(this IEndpointRouteBuilder app)
    {
        RegisterExamples();
        var admin = app.MapGroup("/api/v1/admin/extension-points").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting(PluginEndpoints.RateLimitPolicy).WithMetadata(new RequestSizeLimitAttribute(PluginEndpoints.MaxRequestBodyBytes))
            .WithTags("Administration").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapGet("", async (HttpContext http, ExtensionPointHost host) => Results.Ok(await host.DescribeAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The extension points of plugin API 1.3 with the contributions of the active plugins, their licences and the selections.")
            .WithDescription("A contribution is used only while its plugin is active, it is selected and its licence allows it; 'effective' lists what is in use " +
                             "(empty: the built-in behaviour).")
            .Produces<IReadOnlyList<ExtensionPointInfo>>();

        admin.MapPut("/{point}/selection", async (HttpContext http, ExtensionPointHost host, string point, ExtensionSelectionRequest request) =>
                Results.Ok(await host.SelectAsync(await http.GetAccessScopeAsync(), point, request, http.RequestAborted)))
            .Audited("extension-point.selection-changed")
            .WithSummary("Select the contributions of an extension point (empty keys: the built-in behaviour), globally or for one project.")
            .WithDescription("Keys are '<plugin id>/<extension id>'. Single-contribution points take at most one key; projectId is only accepted by project-scoped points (vector-search).")
            .Produces<ExtensionPointInfo>();

        // Vector space versions (zero-downtime embedding model switch)
        admin.MapGet("/vector-space-builder/projects/{projectId}/versions", async (HttpContext http, VectorSpaceService service, string projectId) =>
                Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("The vector space versions of a project, newest first.").Produces<IReadOnlyList<VectorSpaceVersionInfo>>();
        admin.MapPost("/vector-space-builder/projects/{projectId}/versions", async (HttpContext http, VectorSpaceService service, string projectId,
                    VectorSpaceCreateRequest request) =>
                Results.Ok(await service.CreateAsync(await http.GetAccessScopeAsync(), projectId, request, http.RequestAborted)))
            .Audited("vector-space.version-created")
            .WithSummary("Build a new vector space of the project with another embedding profile in the background (needs a vector-space-builder plugin).")
            .Produces<VectorSpaceVersionInfo>();
        admin.MapPost("/vector-space-builder/versions/{versionId}/cancel", async (HttpContext http, VectorSpaceService service, string versionId) =>
                Results.Ok(await service.CancelAsync(await http.GetAccessScopeAsync(), versionId, http.RequestAborted)))
            .Audited("vector-space.build-cancelled").WithSummary("Cancel the build of a vector space version.").Produces<VectorSpaceVersionInfo>();
        admin.MapPost("/vector-space-builder/versions/{versionId}/activate", async (HttpContext http, VectorSpaceService service, string versionId) =>
                Results.Ok(await service.ActivateAsync(await http.GetAccessScopeAsync(), versionId, http.RequestAborted)))
            .Audited("vector-space.version-activated")
            .WithSummary("Make a ready version the project's active vector space (atomic; the previous one is kept for a rollback).").Produces<VectorSpaceVersionInfo>();
        admin.MapPost("/vector-space-builder/projects/{projectId}/rollback", async (HttpContext http, VectorSpaceService service, string projectId) =>
                Results.Ok(await service.RollbackAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .Audited("vector-space.rolled-back").WithSummary("Return the project to its previous vector space version.").Produces<VectorSpaceVersionInfo>();
        admin.MapDelete("/vector-space-builder/versions/{versionId}", async (HttpContext http, VectorSpaceService service, string versionId) =>
            {
                await service.RemoveAsync(await http.GetAccessScopeAsync(), versionId, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("vector-space.version-removed").WithSummary("Remove a retired or failed vector space version (its vectors are deleted by the next maintenance).")
            .Produces(StatusCodes.Status204NoContent);

        // Project compositions (monorepo partitioning)
        admin.MapGet("/project-partitioning/compositions", async (HttpContext http, ProjectCompositionService service) =>
                Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The project compositions (members searched together under the composition id).").Produces<IReadOnlyList<ProjectCompositionInfo>>();
        admin.MapPut("/project-partitioning/compositions/{id}", async (HttpContext http, ProjectCompositionService service, string id, ProjectCompositionRequest request) =>
                Results.Ok(await service.SaveAsync(await http.GetAccessScopeAsync(), id, request, http.RequestAborted)))
            .Audited("project-composition.saved").WithSummary("Create or replace a project composition (needs a project-partitioning plugin).")
            .Produces<ProjectCompositionInfo>();
        admin.MapDelete("/project-partitioning/compositions/{id}", async (HttpContext http, ProjectCompositionService service, string id) =>
            {
                await service.DeleteAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("project-composition.deleted").WithSummary("Delete a project composition (the member projects stay).").Produces(StatusCodes.Status204NoContent);
        admin.MapGet("/project-partitioning/projects/{projectId}/proposal", async (HttpContext http, ProjectCompositionService service, string projectId) =>
                Results.Ok(await service.ProposeAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("The partitioning plugin's proposal of partitions for a project (read-only; nothing is created).")
            .Produces<IReadOnlyList<ProjectPartitionProposal>>();

        // Indexing analytics, acceleration, branding, savings (read-only)
        admin.MapGet("/indexing-analytics/runs", async (HttpContext http, IndexRunAnalytics analytics, [FromQuery] string? projectId, [FromQuery] DateTimeOffset? since,
                    [FromQuery] int? limit) =>
                Results.Ok(await analytics.ListAsync(await http.GetAccessScopeAsync(), projectId, since, limit, http.RequestAborted)))
            .WithSummary("The metrics of finished indexing runs (stable schema, newest first; at most 500).").Produces<IReadOnlyList<IndexRunMetrics>>();
        admin.MapGet("/execution-providers/detection", async (HttpContext http, ExecutionProviderHost host) =>
            {
                Infrastructure.Plugins.PluginAccessGuard.EnsureAdministrator(await http.GetAccessScopeAsync());
                return Results.Ok(host.Describe());
            })
            .WithSummary("The GPUs and what the selected execution provider pack can use on them (the built-in execution otherwise).")
            .Produces<ExecutionProviderReport>();
        admin.MapGet("/branding", async (HttpContext http, BrandingService branding) =>
            {
                Infrastructure.Plugins.PluginAccessGuard.EnsureAdministrator(await http.GetAccessScopeAsync());
                var current = branding.Current;
                return Results.Ok(new BrandingStatus(current.Source, current.ProductName, current.Logo is not null, current.LogoDark is not null, current.Favicon is not null,
                    current.ThemeCss is not null, current.Footer, current.SignInHeadline, current.EmailLogoPng is not null, current.Problems));
            })
            .WithSummary("The branding in use: its source, what it replaces and what was dropped by the validation.").Produces<BrandingStatus>();
        admin.MapGet("/savings/facts", async (HttpContext http, SavingsMeter meter, [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? projectId,
                    [FromQuery] bool? perUser) =>
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var start = ParseDay(from, "from") ?? today.AddDays(-30);
                var end = ParseDay(to, "to") ?? today;
                return Results.Ok(await meter.ListAsync(await http.GetAccessScopeAsync(), start, end, projectId, perUser ?? false, http.RequestAborted));
            })
            .WithSummary("The measured savings facts per day, channel and operation (optionally per user): calls, context tokens, naive whole-file tokens, time.")
            .Produces<IReadOnlyList<SavingsFact>>();

        // Plugin catalog (signed index, opt-in)
        var catalog = app.MapGroup("/api/v1/admin/plugins/catalog").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting(PluginEndpoints.RateLimitPolicy).WithMetadata(new RequestSizeLimitAttribute(PluginEndpoints.MaxRequestBodyBytes))
            .WithTags("Administration").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);
        catalog.MapGet("", async (HttpContext http, PluginCatalogService service) => Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The plugin catalog settings and the last verified catalog.").Produces<PluginCatalogDocument>();
        catalog.MapPut("", async (HttpContext http, PluginCatalogService service, PluginCatalogSettingsRequest request) =>
                Results.Ok(await service.SetAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("plugin.catalog.settings-changed").WithSummary("Switch the signed plugin catalog on or off and set its https address (off by default).")
            .Produces<PluginCatalogDocument>();
        catalog.MapPost("/refresh", async (HttpContext http, PluginCatalogService service) =>
                Results.Ok(await service.RefreshAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("plugin.catalog.refreshed")
            .WithSummary("Fetch the catalog and its signature and verify them with the trusted publisher keys (nothing is installed).")
            .Produces<PluginCatalogDocument>();

        // Feature map of a project (its readers)
        var features = app.MapGroup("/api/v1/projects/{projectId}/features").RequireAuthorization(Policies.KnowledgeRead).AddEndpointFilter<DomainExceptionFilter>()
            .RequireRateLimiting("api").WithTags("Knowledge").WithProblemResponses();
        features.MapGet("", async (HttpContext http, FeatureMapService service, string projectId) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), projectId, CultureInfo.CurrentUICulture.Name, http.RequestAborted)))
            .WithSummary("The feature map of a project (features, structure, infrastructure) from the feature-map plugin; 'available' is false without one.")
            .Produces<FeatureMapResponse>();
        features.MapGet("/search", async (HttpContext http, FeatureMapService service, string projectId, [FromQuery] string q, [FromQuery] int? limit) =>
                Results.Ok(await service.SearchAsync(await http.GetAccessScopeAsync(), projectId, q, limit ?? 20, http.RequestAborted)))
            .WithSummary("Search the features of a project (needs a feature-map plugin).").Produces<IReadOnlyList<FeatureSearchHit>>();

        // Branding assets for every page, including the sign-in page (404: the built-in brand)
        var branding = app.MapGroup("/branding").AllowAnonymous().WithTags("System").ExcludeFromDescription();
        branding.MapGet("/logo", (BrandingService service) => Asset(service.Current.Logo));
        branding.MapGet("/logo-dark", (BrandingService service) => Asset(service.Current.LogoDark ?? service.Current.Logo));
        branding.MapGet("/favicon", (BrandingService service) => Asset(service.Current.Favicon));
        branding.MapGet("/theme.css", (BrandingService service) => service.Current.ThemeCss is { } css
            ? Results.Text(css, "text/css; charset=utf-8")
            : Results.Text("/* No branding */", "text/css; charset=utf-8"));
        return app;
    }

    /// <summary>Named example bodies of the request types of these endpoints (OpenAPI, API reference).</summary>
    private static void RegisterExamples()
    {
        Documentation.ApiRequestExamples.Register(typeof(ExtensionSelectionRequest),
        [
            new("plugin", "Use a plugin's contribution", new ExtensionSelectionRequest(["contextindex.mcp-write/tools"], null)),
            new("built-in", "Back to the built-in behaviour", new ExtensionSelectionRequest([], null)),
            new("project", "A vector search backend for one project", new ExtensionSelectionRequest(["contextindex.gpu-search/ann"], "shop-backend")),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(VectorSpaceCreateRequest), [new("profile", "Build with another embedding profile", new VectorSpaceCreateRequest("bge-m3"))]);
        Documentation.ApiRequestExamples.Register(typeof(ProjectCompositionRequest),
            [new("shop", "Two partitions searched together", new ProjectCompositionRequest("Shop", ["shop-orders", "shop-billing"]))]);
        Documentation.ApiRequestExamples.Register(typeof(PluginCatalogSettingsRequest),
        [
            new("on", "Use the signed catalog", new PluginCatalogSettingsRequest(true, "https://plugins.example.org/index.json")),
            new("off", "Switch the catalog off", new PluginCatalogSettingsRequest(false, null)),
        ]);
    }

    private static IResult Asset(BrandingAsset? asset) => asset is null
        ? Results.NotFound()
        // An SVG is served as an image with a sandboxing policy: it cannot run scripts even when opened directly.
        : Results.File(asset.Content, asset.MediaType, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue(asset.ETag));

    private static DateOnly? ParseDay(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : throw new ArgumentException($"{name} must be a date (yyyy-MM-dd).", name);
    }
}

/// <summary>The branding in use (no image bytes).</summary>
public sealed record BrandingStatus(string? Source, string? ProductName, bool Logo, bool LogoDark, bool Favicon, bool Theme, string? Footer, string? SignInHeadline,
    bool EmailLogo, IReadOnlyList<string> Problems);
