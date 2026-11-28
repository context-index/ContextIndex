using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The ContextIndex Cloud client under <c>/api/v1/admin/cloud</c> (administrators; the rules of the plugin administration: sessions, CSRF
/// header, rate limit): the connection and the release switches, linking (device flow), the licence e-mail, the store of the signed cloud
/// catalog for this version, free Personal licences, trials, the account's licences and the seat chooser. While the release switch
/// <c>ContextIndex:Commerce:Enabled</c> is off, the overview says so and every other call answers 409. Every change is audited.
/// </summary>
public static class CloudEndpoints
{
    public static IEndpointRouteBuilder MapCloud(this IEndpointRouteBuilder app)
    {
        RegisterExamples();
        var cloud = app.MapGroup("/api/v1/admin/cloud").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting(PluginEndpoints.RateLimitPolicy).WithMetadata(new RequestSizeLimitAttribute(PluginEndpoints.MaxRequestBodyBytes))
            .WithTags("Administration").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        cloud.MapGet("", async (HttpContext http, CloudService service, bool? refresh) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), refresh ?? false, http.RequestAborted)))
            .WithSummary("The ContextIndex Cloud connection: the release switches, the link to an account, the licence e-mail and the free licences.")
            .WithDescription("With refresh=true the cloud's status (its remote release switch) is fetched first. While ContextIndex:Commerce:Enabled is off, only enabled=false is returned and no request is made.")
            .Produces<CloudOverview>();

        cloud.MapPost("/link", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.StartLinkAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.link-started")
            .WithSummary("Start linking this installation to a ContextIndex Cloud account (device flow): returns the code to approve in the browser.")
            .Produces<CloudOverview>();
        cloud.MapPost("/link/poll", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.PollLinkAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.linked")
            .WithSummary("Check once whether the link was approved (respects the cloud's interval); when it was, the instance token is stored encrypted.")
            .WithDescription("A refused or expired code ends the link (400 with the reason).")
            .Produces<CloudOverview>();
        cloud.MapDelete("/link", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.UnlinkAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.unlinked")
            .WithSummary("Unlink this installation from the ContextIndex Cloud account (or cancel a link in progress); installed licences are kept.")
            .Produces<CloudOverview>();
        cloud.MapPut("/settings", async (HttpContext http, CloudService service, CloudSettingsRequest request) =>
                Results.Ok(await service.SetSettingsAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("cloud.settings-changed")
            .WithSummary("Set the licence e-mail: the account of this installation that seats are activated for (empty: the acting administrator).")
            .Produces<CloudOverview>();

        cloud.MapGet("/store", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.GetStoreAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The cloud store: the verified catalog of exactly this ContextIndex version with what is installed and licensed here.")
            .Produces<CloudStore>();
        cloud.MapPost("/store/refresh", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.RefreshCatalogAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.catalog-refreshed")
            .WithSummary("Fetch the signed cloud catalog of this ContextIndex version and verify it with the cloud's licence key (nothing is installed).")
            .Produces<CloudStore>();
        cloud.MapGet("/terms", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.GetTermsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The current licence terms (version and link), shown with the non-commercial confirmation of a free Personal licence.")
            .Produces<CloudTerms>();
        cloud.MapPost("/store/{pluginId}/free-license", async (HttpContext http, CloudService service, string pluginId, CloudFreeLicenseRequest request) =>
                Results.Ok(await service.RequestFreeLicenseAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("cloud.free-license.requested")
            .WithSummary("Request the free Personal licence of a plugin (non-commercial use only; no account needed) and activate its seat online.")
            .WithDescription("nonCommercial must be true and termsVersion the version of the licence terms that were shown. The licence renews automatically " +
                             "every 30 days while this server is online; offline the plugin stops new work when it expires, its data stays.")
            .Produces<CloudLicenseResult>();
        cloud.MapPost("/store/{pluginId}/trial", async (HttpContext http, CloudService service, string pluginId, CloudTrialRequest request) =>
                Results.Ok(await service.StartTrialAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("cloud.trial.started")
            .WithSummary("Start a trial of a plugin (its length is the cloud's) and activate its seat; sends hardware hashes only, never hardware values.")
            .WithDescription("A plugin that is not compatible with this ContextIndex (see compatibility in the store) is refused with the same reason.")
            .Produces<CloudLicenseResult>();
        cloud.MapPost("/store/{pluginId}/install", async (HttpContext http, CloudPackageDownloads downloads, string pluginId, CloudPackageInstallRequest request) =>
                Results.Ok(await downloads.InstallAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("cloud.package.installed")
            .WithSummary("Download the plugin's package for exactly this ContextIndex version from the cloud store and install it (approve it afterwards).")
            .WithDescription("Needs a linked account (download session, scope downloads). The parts are checked against the signed catalog of this version " +
                             "(sizes and SHA-256) and installed like an upload. A plugin that is not compatible is refused with its reason (\"This plugin is not " +
                             "compatible: your ContextIndex version is X, the plugin requires version Y ...\"). A free plugin that may become paid needs " +
                             "acceptFreeTerms with the terms version, unless the current terms were accepted for it before.")
            .Produces<Infrastructure.Plugins.PluginInstallResult>();

        cloud.MapPost("/licenses/sync", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.SyncLicensesAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.licenses-synced")
            .WithSummary("Fetch the licences of the linked account, install new and renewed ones and activate their seats online.")
            .Produces<CloudLicenseSync>();
        cloud.MapGet("/licenses/{pluginId}/seats", async (HttpContext http, CloudService service, string pluginId) =>
                Results.Ok(await service.ListSeatsAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .WithSummary("The seats of the installed cloud licence of a plugin (free, taken, this installation): the seat chooser on activation.")
            .WithDescription("Activate a chosen seat with POST /api/v1/admin/plugins/licenses/{pluginId}/seats/activate-online and its seat number.")
            .Produces<CloudSeatChoice>();
        return app;
    }

    private static void RegisterExamples()
    {
        Documentation.ApiRequestExamples.Register(typeof(CloudSettingsRequest),
        [
            new("email", "Activate seats for this account", new CloudSettingsRequest("admin@example.org")),
            new("default", "The acting administrator", new CloudSettingsRequest(null)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudFreeLicenseRequest),
            [new("confirm", "Non-commercial use confirmed for the shown terms", new CloudFreeLicenseRequest(true, "2026-11"))]);
        Documentation.ApiRequestExamples.Register(typeof(CloudPackageInstallRequest),
        [
            new("default", "Download and install the package of this version", new CloudPackageInstallRequest()),
            new("free-terms", "A free plugin that may become paid: the free-plugin terms accepted", new CloudPackageInstallRequest(true, Infrastructure.Plugins.FreePluginTerms.Version)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(Infrastructure.Plugins.PluginHostVersionUpdateRequest),
        [
            new("all", "Download every matching version (consent given)", new Infrastructure.Plugins.PluginHostVersionUpdateRequest(true)),
            new("one", "Only one plugin", new Infrastructure.Plugins.PluginHostVersionUpdateRequest(true, ["contextindex.nvidia-acceleration"])),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudTrialRequest),
        [
            new("linked", "This installation is linked to an account", new CloudTrialRequest()),
            new("email", "Not linked: the administrator's e-mail", new CloudTrialRequest("admin@example.org")),
        ]);
    }
}
