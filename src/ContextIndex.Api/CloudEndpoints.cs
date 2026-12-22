// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
            .WithSummary("Set the licence e-mail (the account of this installation that seats are activated for; empty: the acting administrator) and whether the signed catalog is checked automatically (catalogAutoCheck, on by default; omitted: unchanged).")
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
                             "every 30 days while this server is online; offline the plugin stops new work when it expires, its data stays. " +
                             "use (person-private, person-project or organisation) makes the free-licence declaration; without it, and without one stored for the " +
                             "current licence terms, the request is refused (400, use) and nothing is sent to the ContextIndex Cloud.")
            .Produces<CloudLicenseResult>();
        cloud.MapPost("/free-plugin-licenses/{pluginId}", async (HttpContext http, CloudService service, string pluginId, CloudFreeLicenseDeclarationRequest? declaration) =>
                Results.Ok(await service.RequestFreePluginLicenseAsync(await http.GetAccessScopeAsync(), pluginId, declaration, http.RequestAborted)))
            .Audited("cloud.free-plugin-license.requested")
            .WithSummary("Request the free licence of an installed free plugin now (commercial use included, no confirmation) and activate its seat online.")
            .WithDescription("ContextIndex requests this licence automatically when a free plugin is installed and renews it while the server is online. " +
                             "A free plugin without a valid licence is loaded but inactive; once activated, the licence also works offline until it expires plus the grace days. " +
                             "Send the free-licence declaration in the optional body {use, termsVersion} or make it before (PUT free-license-declaration); without it, and without one " +
                             "stored for the current licence terms, the request is refused (400, use) and nothing is sent to the ContextIndex Cloud.")
            .Produces<CloudLicenseResult>();
        cloud.MapGet("/free-license-declaration", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.GetFreeLicenseDeclarationAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The free-licence declaration of this installation: who uses ContextIndex (a private person for private purposes or for a project, or a company or organisation).")
            .WithDescription("required=true: none was made, or the licence terms changed since. Until it is made, a free licence request without use is refused (400) and " +
                             "no new free licence is requested automatically; licences requested before are renewed. The declaration is recorded with the free licences; " +
                             "it does not change what they allow.")
            .Produces<CloudFreeLicenseDeclaration>();
        cloud.MapPut("/free-license-declaration", async (HttpContext http, CloudService service, CloudFreeLicenseDeclarationRequest request) =>
                Results.Ok(await service.SetFreeLicenseDeclarationAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("cloud.free-license-declaration.changed")
            .WithSummary("Make or change the free-licence declaration: use = person-private, person-project or organisation, for the licence terms shown (termsVersion, default the current version).")
            .WithDescription("Sent to the ContextIndex Cloud with every free licence request, renewals included; the free licences of this installation are requested again with it " +
                             "at the next maintenance pass while online. It is only recorded: free plugins stay free for any use.")
            .Produces<CloudFreeLicenseDeclaration>();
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
                             "compatible: your ContextIndex version is X, the plugin requires version Y ...\"). A free plugin with free-plugin terms needs " +
                             "acceptFreeTerms with the terms version, unless the current terms were accepted for it before.")
            .Produces<Infrastructure.Plugins.PluginInstallResult>();

        cloud.MapPost("/store/{pluginId}/purchase", async (HttpContext http, CloudService service, string pluginId, CloudPurchaseRequest request) =>
                Results.Ok(await service.StartPurchaseAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("cloud.purchase.started")
            .WithSummary("Buy a plugin: Business (default) or Professional, seats, user seats, currency; returns the Stripe Checkout address to open in the browser.")
            .WithDescription("email is the licence e-mail Checkout is prefilled with; emailConfirmed must be true. In accounts mode the installation must be linked first. " +
                             "deviceAlreadyLicensed in the answer: this device already holds a seat of the plugin, the new seat is for another device. Then poll POST /api/v1/admin/cloud/purchase/poll.")
            .Produces<CloudPurchaseResult>();
        cloud.MapPost("/purchase/poll", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.PollPurchaseAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.purchase.completed")
            .WithSummary("Check once whether the purchase was paid (respects the cloud's interval); when it was, the licences are installed and the licence key is returned once.")
            .Produces<CloudPurchaseResult>();
        cloud.MapDelete("/purchase", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.ClearPurchaseAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("cloud.purchase.cleared")
            .WithSummary("Forget the purchase in progress and dismiss the licence key of the last purchase.")
            .Produces<CloudOverview>();
        cloud.MapPost("/recover", async (HttpContext http, CloudService service, CloudRecoverRequest request) =>
                Results.Ok(await service.RecoverAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("cloud.recovered")
            .WithSummary("Link this installation again with a licence key and the e-mail used at checkout, and install the account's licences.")
            .Produces<CloudPurchaseResult>();

        cloud.MapGet("/subscriptions", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.GetSubscriptionsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The paid subscriptions of this server: the licence with its grace period, the free device moves left and the refund window and state.")
            .Produces<CloudSubscriptions>();
        cloud.MapPost("/licenses/{pluginId}/refund", async (HttpContext http, CloudService service, string pluginId, CloudRefundRequest request) =>
                Results.Ok(await service.RequestRefundAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)))
            .Audited("cloud.refund.requested")
            .WithSummary("Request a refund of the plugin's subscription (voluntary window of 3 days after the first payment; every request is reviewed).")
            .WithDescription("Normally the request is pending review and the plugin keeps working until the licence is revoked; with automatic refunds on, a request inside the window is refunded at once and the licence is removed.")
            .Produces<CloudSubscriptions>();
        cloud.MapGet("/artifacts", async (HttpContext http, CloudService service, string pluginId, string? kind) =>
                Results.Ok(await service.ListArtifactsAsync(await http.GetAccessScopeAsync(), pluginId, kind, http.RequestAborted)))
            .WithSummary("The downloads of a plugin: its package of exactly this ContextIndex version, index bundles, models and other files.")
            .WithDescription("kind: plugin-package, index-bundle, model or other (optional).")
            .Produces<IReadOnlyList<CloudArtifact>>();
        cloud.MapGet("/downloads/quota", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.GetQuotaAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The download quota of each subscription in this billing cycle and the account's download credit, with the credit packs to buy.")
            .Produces<CloudQuotaInfo>();
        cloud.MapGet("/downloads", async (HttpContext http, CloudService service) =>
                Results.Ok(await service.ListDownloadsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The downloads of this server with their progress (running, interrupted, completed, failed).")
            .Produces<IReadOnlyList<CloudDownloadInfo>>();
        cloud.MapPost("/downloads", async (HttpContext http, CloudService service, CloudDownloadRequest request) =>
                Results.Ok(await service.StartDownloadAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("cloud.download.started")
            .WithSummary("Start a download: the parts are downloaded in the background and verified.")
            .WithDescription("Parts resume with HTTP Range after an interruption or a restart; expired links are renewed.")
            .Produces<CloudDownloadInfo>();
        cloud.MapDelete("/downloads/{id}", async (HttpContext http, CloudService service, string id) =>
                Results.Ok(await service.CancelDownloadAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("cloud.download.cancelled")
            .WithSummary("Cancel a download or remove a finished one from the list; its files are deleted.")
            .Produces<IReadOnlyList<CloudDownloadInfo>>();
        cloud.MapPost("/downloads/{id}/install", async (HttpContext http, CloudService service, string id) =>
                Results.Ok(await service.InstallDownloadAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("plugin.package.installed")
            .WithSummary("Install a downloaded plugin package (the same signature, policy and licence checks as an upload).")
            .Produces<ContextIndex.Infrastructure.Plugins.PluginInstallResult>();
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
            new("catalog-on-request", "Check the catalog only on request", new CloudSettingsRequest("admin@example.org", false)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudFreeLicenseRequest),
            [new("confirm", "Non-commercial use confirmed for the shown terms", new CloudFreeLicenseRequest(true, "2026-11", Use: CloudFreeLicenseUses.PersonPrivate))]);
        Documentation.ApiRequestExamples.Register(typeof(CloudFreeLicenseDeclarationRequest),
        [
            new("person-project", "A private person, for a project (work, a client or a business)", new CloudFreeLicenseDeclarationRequest(CloudFreeLicenseUses.PersonProject, "2026-11")),
            new("organisation", "A company or organisation", new CloudFreeLicenseDeclarationRequest(CloudFreeLicenseUses.Organisation)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudPurchaseRequest),
        [
            new("business", "Business with three device seats, prefilled e-mail", new CloudPurchaseRequest("Business", 3, null, null, "admin@example.org", true)),
            new("professional", "Professional (one person, one seat) in CHF", new CloudPurchaseRequest("Professional", 1, null, "chf", "admin@example.org", true)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudRecoverRequest),
            [new("recover", "Licence key and the e-mail used at checkout", new CloudRecoverRequest("CIK-0123-4567-89AB", "admin@example.org"))]);
        Documentation.ApiRequestExamples.Register(typeof(CloudRefundRequest),
            [new("reason", "With a reason for the reviewer", new CloudRefundRequest("The plugin does not support our GPU."))]);
        Documentation.ApiRequestExamples.Register(typeof(CloudDownloadRequest),
            [new("package", "The plugin package of this version", new CloudDownloadRequest("art_contextindex.nvidia-acceleration", "contextindex.nvidia-acceleration"))]);
        Documentation.ApiRequestExamples.Register(typeof(CloudPackageInstallRequest),
        [
            new("default", "Download and install the package of this version", new CloudPackageInstallRequest()),
            new("free-terms", "A free plugin with free-plugin terms: the terms accepted", new CloudPackageInstallRequest(true, Infrastructure.Plugins.FreePluginTerms.Version)),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(Infrastructure.Plugins.PluginHostVersionUpdateRequest),
        [
            new("all", "Download every matching version (consent given)", new Infrastructure.Plugins.PluginHostVersionUpdateRequest(true)),
            new("one", "Only one plugin", new Infrastructure.Plugins.PluginHostVersionUpdateRequest(true, ["contextindex.nvidia-acceleration"])),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(Infrastructure.Plugins.PluginUntestedAcknowledgeRequest),
        [
            new("all", "Every untested plugin keeps running", new Infrastructure.Plugins.PluginUntestedAcknowledgeRequest()),
            new("one", "Only one plugin", new Infrastructure.Plugins.PluginUntestedAcknowledgeRequest(["contextindex.nvidia-acceleration"])),
        ]);
        Documentation.ApiRequestExamples.Register(typeof(CloudTrialRequest),
        [
            new("linked", "This installation is linked to an account", new CloudTrialRequest()),
            new("email", "Not linked: the administrator's e-mail", new CloudTrialRequest("admin@example.org")),
        ]);
    }
}
