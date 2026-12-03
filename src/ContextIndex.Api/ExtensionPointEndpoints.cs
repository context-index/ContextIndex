// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
                return Results.Ok(await host.DescribeAsync(http.RequestAborted));
            })
            .WithSummary("The GPUs, every selected acceleration pack, what each can use on every GPU, the provider chosen per GPU and the installs.")
            .WithDescription("Several packs can be active together (NVIDIA, AMD, Intel). 'choices' shows per GPU the selection (auto, built-in or '<key>#<provider>') and " +
                             "the provider in effect; 'packs[].components' lists what a pack installs (vendor runtimes, Windows ML providers) with its licences.")
            .Produces<ExecutionProviderReport>();
        admin.MapPut("/execution-providers/devices", async (HttpContext http, ExecutionProviderHost host, ExecutionProviderDeviceRequest request) =>
                Results.Ok(await host.SelectDeviceAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("execution-provider.device-selection-changed")
            .WithSummary("Choose the execution provider of a GPU: auto (the first pack that can use it), built-in, or one pack's provider ('<plugin id>/<extension id>#<provider>').")
            .Produces<ExecutionProviderReport>();
        admin.MapPost("/execution-providers/install", async (HttpContext http, ExecutionProviderHost host, ExecutionProviderInstallRequestBody request) =>
                Results.Accepted(null, await host.InstallAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("execution-provider.component-installed")
            .WithSummary("Install a component an acceleration pack lists (a vendor runtime download, a Windows ML provider) in the background; vendor licences must be accepted.")
            .WithDescription("Answers 202 with the install's status; GET .../detection shows its progress ('installs'). The licence acceptance and the outcome are audited.")
            .Produces<ExecutionProviderInstallStatus>(StatusCodes.Status202Accepted);
        admin.MapGet("/execution-providers/pack-suggestions", async (HttpContext http, IAccelerationPackSuggestions suggestions) =>
            {
                var scope = await http.GetAccessScopeAsync();
                Infrastructure.Plugins.PluginAccessGuard.EnsureAdministrator(scope);
                return Results.Ok(await suggestions.ListAllAsync(scope, http.RequestAborted));
            })
            .WithSummary("The acceleration packs suggested for the GPUs and NPUs of this machine, with the calling user's dismissal state.")
            .WithDescription("One entry per device and pack that serves it while the pack is not installed or not active (nothing while plugins are off). 'action' is install " +
                             "(open the pack in the plugin store), activate (the pack is installed but not active) or docs (installing plugins is off). 'dismissal' is none, " +
                             "not-now (until 'dismissedUntil') or for-good. 'key' is what the dismiss call takes.")
            .Produces<IReadOnlyList<AccelerationPackSuggestionView>>();
        admin.MapPost("/execution-providers/pack-suggestions/dismiss", async (HttpContext http, IAccelerationPackSuggestions suggestions, AccelerationPackDismissRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                Infrastructure.Plugins.PluginAccessGuard.EnsureAdministrator(scope);
                if (string.IsNullOrWhiteSpace(request.Key)) throw new ContextIndex.Modules.Projects.ValidationException(new Dictionary<string, string[]> { ["key"] = ["The key of a suggestion is required."] });
                await suggestions.DismissAsync(scope, request.Key, request.Forever, http.RequestAborted);
                return Results.Ok(await suggestions.ListAllAsync(scope, http.RequestAborted));
            })
            .Audited("plugin.acceleration-suggestion-dismissed")
            .WithSummary("Dismiss the suggestion of an acceleration pack for one device, for this user: for a week (not now) or for good.")
            .WithDescription("Answers the updated list. An unknown key answers 404. The dismissal is audited once (old to new); repeating it changes nothing.")
            .Produces<IReadOnlyList<AccelerationPackSuggestionView>>();
        admin.MapDelete("/execution-providers/pack-suggestions/dismissals", async (HttpContext http, IAccelerationPackSuggestions suggestions) =>
            {
                var scope = await http.GetAccessScopeAsync();
                Infrastructure.Plugins.PluginAccessGuard.EnsureAdministrator(scope);
                await suggestions.ResetAsync(scope, http.RequestAborted);
                return Results.Ok(await suggestions.ListAllAsync(scope, http.RequestAborted));
            })
            .Audited("plugin.acceleration-suggestion-reset")
            .WithSummary("Show every dismissed acceleration pack suggestion of this user again.")
            .WithDescription("Answers the updated list. Audited once with the number of dismissed suggestions (old to new).")
            .Produces<IReadOnlyList<AccelerationPackSuggestionView>>();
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
            .WithDescription("A value set by the configuration (ContextIndex:Plugins:Catalog:Enabled, ContextIndex:Plugins:Catalog:Url) cannot be changed here, and in " +
                             "the official container the address comes only from the configuration: such a change is refused with 409 and the problem code " +
                             "plugin-catalog-locked (with setting and reason; GET shows enabledLocked, urlLocked and urlLockReason). Switching the catalog on or " +
                             "off stays allowed unless the configuration sets it. Development: http on 127.0.0.1, localhost or [::1] is accepted in the " +
                             "Development environment or with ContextIndex:Plugins:Catalog:AllowLoopbackHttp, never in the container.")
            .Produces<PluginCatalogDocument>();
        catalog.MapPost("/refresh", async (HttpContext http, PluginCatalogService service) =>
                Results.Ok(await service.RefreshAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("plugin.catalog.refreshed")
            .WithSummary("Fetch the catalog and its signature and verify them with the trusted publisher keys (nothing is installed).")
            .Produces<PluginCatalogDocument>();
        catalog.MapGet("/plugins", async (HttpContext http, PluginCatalogService service) => Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The catalog's plugins with their verdict for this computer (compatible or not, and why), the installed version and whether each can be installed here.")
            .Produces<IReadOnlyList<PluginCatalogItem>>();
        catalog.MapPost("/plugins/{pluginId}/install", async (HttpContext http, PluginCatalogService service, string pluginId, PluginCatalogInstallRequest request) =>
                Results.Ok(await service.InstallAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("plugin.catalog.installed")
            .WithSummary("Download a plugin of the verified catalog, check its SHA-256 and install it (it still needs an approval to run).")
            .WithDescription("Refused for a plugin that does not fit this computer. A free plugin with free-plugin terms needs acceptFreeTerms with the terms version " +
                             "(the acceptance is stored with the plugin's install record and audited).")
            .Produces<Infrastructure.Plugins.PluginInstallResult>();


        // Favourites of the plugin store (each administrator's own; synced with the linked ContextIndex Cloud account when it offers them)
        var favorites = app.MapGroup("/api/v1/admin/plugins/store/favorites").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting(PluginEndpoints.RateLimitPolicy).WithTags("Administration").WithProblemResponses();
        favorites.MapGet("", async (HttpContext http, PluginStoreFavoritesService service) => Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Your favourite plugins of the plugin store and whether they are synced with the linked ContextIndex Cloud account.")
            .Produces<PluginFavoritesView>();
        favorites.MapPut("/{pluginId}", async (HttpContext http, PluginStoreFavoritesService service, string pluginId) =>
                Results.Ok(await service.SetAsync(await http.GetAccessScopeAsync(), pluginId, true, http.RequestAborted)))
            .Audited("plugin-store.favorite-changed").WithSummary("Mark a plugin of the store as one of your favourites.")
            .Produces<PluginFavoritesView>();
        favorites.MapDelete("/{pluginId}", async (HttpContext http, PluginStoreFavoritesService service, string pluginId) =>
                Results.Ok(await service.SetAsync(await http.GetAccessScopeAsync(), pluginId, false, http.RequestAborted)))
            .Audited("plugin-store.favorite-changed").WithSummary("Remove a plugin from your favourites of the store.")
            .Produces<PluginFavoritesView>();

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
        Documentation.ApiRequestExamples.Register(typeof(PluginCatalogInstallRequest),
        [
            new("free", "Install a free plugin with free-plugin terms", new PluginCatalogInstallRequest(true, Infrastructure.Plugins.FreePluginTerms.Version)),
            new("paid", "Install a plugin without free-plugin terms", new PluginCatalogInstallRequest(false, null)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(ExecutionProviderDeviceRequest),
        [
            new("cuda", "CUDA for a GPU", new ExecutionProviderDeviceRequest("vk:10de-2c59-0", "contextindex.nvidia-acceleration/nvidia#cuda")),
            new("auto", "Back to automatic", new ExecutionProviderDeviceRequest("vk:10de-2c59-0", ExecutionProviderSelections.Auto)),
            new("built-in", "The built-in provider (DirectML)", new ExecutionProviderDeviceRequest("vk:10de-2c59-0", ExecutionProviderSelections.BuiltIn)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(AccelerationPackDismissRequest),
        [
            new("not-now", "Not now: hide the suggestion for a week", new AccelerationPackDismissRequest("contextindex.nvidia-acceleration|gpu:nvidia:nvidia geforce rtx 5080", false)),
            new("for-good", "Don't suggest again for this device", new AccelerationPackDismissRequest("contextindex.nvidia-acceleration|gpu:nvidia:nvidia geforce rtx 5080", true)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(ExecutionProviderInstallRequestBody),
            [new("cuda", "Download the CUDA runtime", new ExecutionProviderInstallRequestBody("contextindex.nvidia-acceleration/nvidia", "cuda-runtime", true))]);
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
