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
/// Plugin administration under <c>/api/v1/admin/plugins</c>: list, approve, revoke, re-scan, re-index, install/update/remove
/// packages, trusted publisher keys, the package policy and plugin licenses. Interactive
/// administrator sessions only (API keys and OAuth tokens are rejected), administrator permission re-checked from the
/// database per request, CSRF header required for state changes, dedicated rate limit and small request bodies.
/// </summary>
public static class PluginEndpoints
{
    /// <summary>Rate-limit policy of the plugin administration endpoints (defined by the web host).</summary>
    public const string RateLimitPolicy = "plugin-admin";
    public const int MaxRequestBodyBytes = 16 * 1024;
    public const int MaxLicenseBytes = 64 * 1024;
    public const int SeatCertificateMaxBytes = 16 * 1024;

    /// <summary>A file the license service produced (activation request, deactivation receipt) as a download.</summary>
    private static IResult File(PluginLicenseFileResult file) => Results.File(file.Content, file.ContentType, file.FileName);

    public static IEndpointRouteBuilder MapPluginAdministration(this IEndpointRouteBuilder app)
    {
        var plugins = app.MapGroup("/api/v1/admin/plugins").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting(RateLimitPolicy)
            // Kestrel enforces the limit while receiving; ReadBoundedJsonAsync enforces it for every server.
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBodyBytes)).WithTags("Administration").WithProblemResponses()
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        plugins.MapGet("", async (HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Discovered plugins with status, hashes, dependencies and contributions, plus all approvals.")
            .WithDescription("Statuses: blocked-by-configuration, not-approved, changed (a file differs from the approved one), approved, active, failed, requires-restart. " +
                             "Approvals come from the database (revocable) or from ContextIndex:Plugins:ApprovedSha256 (read-only).")
            .Produces<PluginOverview>();

        plugins.MapGet("/{pluginId}/lifecycle", async (string pluginId, HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.GetLifecycleAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .WithSummary("Show the plugin lifecycle, contributions and next action.")
            .Produces<PluginLifecycle>().ProducesProblem(StatusCodes.Status404NotFound);

        plugins.MapPost("/approvals", async (HttpContext http, PluginAdministrationService service) =>
                await ReadBoundedJsonAsync<ApprovePluginRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await service.ApproveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.approved").Accepts<ApprovePluginRequest>("application/json")
            .WithSummary("Approve a discovered plugin and activate it (analyzer plugins immediately; connector and embedding plugins after a restart).")
            .WithDescription("Path, SHA-256 and manifest SHA-256 must match the files on disk. Send confirmPluginId with the exact plugin id, or reviewed: true for a package signed by a trusted publisher. " +
                             "Plugins run with the permissions of ContextIndex. The approval is stored in the database and audited.")
            .Produces<PluginActionResult>();

        plugins.MapDelete("/approvals/{sha256}", async (HttpContext http, PluginAdministrationService service, string sha256) =>
                Results.Ok(await service.RevokeAsync(await http.GetAccessScopeAsync(), sha256, http.RequestAborted)))
            .Audited("plugin.revoked").WithSummary("Revoke the database approval of a plugin (by the SHA-256 of its main assembly) and deactivate it.")
            .WithDescription("Analyzer plugins are deactivated immediately (runs in progress finish); plugins contributing services stay active until a restart. " +
                             "Approvals from the configuration cannot be revoked here (409).")
            .Produces<PluginActionResult>();

        plugins.MapPost("/rescan", async (HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.RescanAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("plugin.rescanned").WithSummary("Re-scan the plugins directory, activate approved plugins that are not loaded and deactivate plugins without approval.")
            .Produces<PluginOverview>();

        plugins.MapPost("/reindex", async (HttpContext http, PluginAdministrationService service) =>
                await ReadBoundedJsonAsync<PluginReindexRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    var (request, _) => Results.Accepted("/api/v1/manage/runs",
                        await service.ReindexAllAsync(await http.GetAccessScopeAsync(), request?.FullRebuild ?? false, http.RequestAborted)),
                })
            .Audited("plugin.reindex-requested").Accepts<PluginReindexRequest>("application/json")
            .WithSummary("Queue an indexing run for every project so files of new or removed plugin analyzers are re-analyzed.")
            .Produces<PluginReindexResult>(StatusCodes.Status202Accepted);

        // Declared permissions (plugin API 1.6): list, grant or deny; credentials (encrypted, never returned).
        plugins.MapGet("/permissions", async (HttpContext http, PluginAdministrationService service) =>
                Results.Ok(await service.ListPermissionsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The permissions every installed plugin declares (network hosts and endpoints, credentials, sensitive capabilities) with the decisions.")
            .WithDescription("States: granted, denied, pending (not decided yet, or an update asks for more than was granted). Summary per plugin: none, granted, " +
                             "limited (an optional permission is not granted), pending or denied (a required one; the plugin is not loaded). Credentials show only " +
                             "whether a value is stored, never the value.")
            .Produces<IReadOnlyList<PluginPermissionsInfo>>();

        plugins.MapGet("/permissions/{pluginId}", async (HttpContext http, PluginAdministrationService service, string pluginId) =>
                Results.Ok(await service.GetPermissionsAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .WithSummary("The declared permissions of one plugin with the decisions.")
            .Produces<PluginPermissionsInfo>();

        plugins.MapPut("/permissions/{pluginId}", async (HttpContext http, PluginAdministrationService service, string pluginId) =>
                await ReadBoundedJsonAsync<DecidePluginPermissionsRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await service.DecidePermissionsAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.permission.granted").Accepts<DecidePluginPermissionsRequest>("application/json")
            .WithSummary("Grant or deny declared permissions of a plugin; the plugin is activated or deactivated when its required permissions change.")
            .WithDescription("decisions: [{ id: 'network:api.github.com', granted: true }, { id: 'network:@qdrant', granted: true, address: 'http://qdrant.internal:6333' }]. " +
                             "A network endpoint (network:@<name>) is granted for the address given: an absolute http or https URL without user name, password, " +
                             "query or fragment. Every change is audited (plugin.permission.granted, plugin.permission.denied, old → new). Optional permissions " +
                             "and endpoint addresses apply to the running plugin immediately.")
            .Produces<PluginPermissionsResult>();

        plugins.MapPut("/credentials/{pluginId}/{name}", async (HttpContext http, PluginCredentialService credentials, string pluginId, string name) =>
                await ReadBoundedJsonAsync<SetPluginCredentialRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await credentials.SetAsync(await http.GetAccessScopeAsync(), pluginId, name, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.credential.set").Accepts<SetPluginCredentialRequest>("application/json")
            .WithSummary("Enter or replace a credential the plugin declares; it is encrypted at once and never returned, logged or audited.")
            .Produces<PluginCredentialInfo>();

        plugins.MapDelete("/credentials/{pluginId}/{name}", async (HttpContext http, PluginCredentialService credentials, string pluginId, string name) =>
            {
                await credentials.RemoveAsync(await http.GetAccessScopeAsync(), pluginId, name, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("plugin.credential.removed").WithSummary("Remove a stored plugin credential.")
            .Produces(StatusCodes.Status204NoContent);

        var pluginOptions = app.ServiceProvider.GetRequiredService<Infrastructure.Configuration.PluginOptions>();
        var maxPackageBytes = Math.Clamp(pluginOptions.MaxPackageSizeMegabytes, 1, 512) * 1024L * 1024;
        plugins.MapPost("/packages", async (HttpContext http, PluginPackageInstaller installer, string? fileName, string? acceptFreeTerms) =>
            {
                // Checked before the body is read: nothing is received, validated or audited while installation is not offered.
                if (!pluginOptions.PackageInstallAvailable) return InstallUnavailable(http);
                if (http.Request.ContentLength > maxPackageBytes)
                    return Results.Problem($"The package must not exceed {maxPackageBytes / (1024 * 1024)} MB.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request too large");
                return Results.Ok(await installer.InstallAsync(await http.GetAccessScopeAsync(), http.Request.Body, fileName, allowUnverifiedOverride: false, http.RequestAborted,
                    acceptedFreeTermsVersion: string.IsNullOrWhiteSpace(acceptFreeTerms) ? null : acceptFreeTerms.Trim()));
            })
            .Audited("plugin.package.installed").WithMetadata(new RequestSizeLimitAttribute(maxPackageBytes))
            .Accepts<Stream>("application/vnd.contextindex.plugin-package", "application/zip", "application/octet-stream")
            .WithSummary("Install or update a plugin package (.cipkg) without a restart; the package must then be approved to run.")
            .WithDescription("The request body is the package file (ZIP). It is validated completely (paths, file types, sizes, manifest, host compatibility, " +
                             "publisher signature, package policy) before it is moved into <plugins>/<plugin id>/. An update keeps the running version active until the " +
                             "new version is approved; approving swaps it without a restart. Rejections return 400 and are audited. " +
                             "While no plugins are published (ContextIndex:Plugins:PackageInstallAvailable is off, the default) the endpoint returns 409 " +
                             "with the problem code plugin-install-unavailable and, when known, the release page (releasesUrl) where new plugins are announced. " +
                             "A free plugin that may become paid (manifest pricing) needs acceptFreeTerms=<terms version> (the free-plugin terms were shown and accepted).")
            .Produces<PluginInstallResult>();

        plugins.MapDelete("/packages/{pluginId}", async (HttpContext http, PluginPackageInstaller installer, string pluginId) =>
                Results.Ok(await installer.UninstallAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .Audited("plugin.package.uninstalled").WithSummary("Remove an installed plugin: revoke its approvals, deactivate it without a restart and delete its package folder.")
            .WithDescription("Plugins contributing source connectors or embedding providers stay active until a restart. The plugin's license and protected data are kept.")
            .Produces<PluginActionResult>();

        plugins.MapGet("/host-version", async (HttpContext http, PluginHostVersionService service) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("First-party plugins and this ContextIndex version: which installed plugins were built for another version (after an update) and the matching versions the cloud store offers.")
            .WithDescription("First-party plugins are released with every ContextIndex version under that same version (manifest hostVersion). Each plugin has its " +
                             "compatibility verdict (code, message: \"This plugin is not compatible: your ContextIndex version is X, the plugin requires version Y\" " +
                             "and what to do). No request is made to the cloud: the offer comes from the last verified cloud catalog of this version.")
            .Produces<PluginHostVersionStatus>();
        plugins.MapPost("/host-version/update", async (HttpContext http, PluginHostVersionService service) =>
                await ReadBoundedJsonAsync<PluginHostVersionUpdateRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await service.UpdateAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.host-version.updated").Accepts<PluginHostVersionUpdateRequest>("application/json")
            .WithSummary("Download the plugin versions that match this ContextIndex from the cloud store and install them (consent required; approve them afterwards).")
            .WithDescription("consent must be true (the administrator agreed to the downloads). pluginIds limits the update (default: every flagged plugin). " +
                             "Each package is downloaded through a download session of the linked ContextIndex Cloud account, checked against the signed catalog " +
                             "(sizes and SHA-256) and installed like an upload; the running version stays active until the new one is approved. Each plugin is " +
                             "reported on its own (updated, unchanged or failed with the reason).")
            .Produces<PluginHostVersionUpdateResult>();

        plugins.MapGet("/publishers", async (PluginTrustStore trust, CancellationToken cancellationToken) => Results.Ok(await trust.ListAsync(cancellationToken)))
            .WithSummary("Trusted publisher keys for package signatures (built-in, configuration and administrator-added).")
            .Produces<IReadOnlyList<TrustedPublisherInfo>>();

        plugins.MapPost("/publishers/preview", async (HttpContext http) =>
                await ReadBoundedJsonAsync<PublisherKeyPreviewRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(PluginTrustStore.Preview(request.PublicKey ?? "")),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Accepts<PublisherKeyPreviewRequest>("application/json")
            .WithSummary("Compute the fingerprint and algorithm of a publisher public key before trusting it.")
            .Produces<PublisherKeyPreview>();

        plugins.MapPost("/publishers", async (HttpContext http, PluginTrustStore trust) =>
                await ReadBoundedJsonAsync<AddPublisherKeyRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await trust.AddAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.publisher-key.added").Accepts<AddPublisherKeyRequest>("application/json")
            .WithSummary("Trust a publisher key. expectedFingerprint must equal the key's SHA-256 fingerprint as communicated by the publisher.")
            .Produces<TrustedPublisherInfo>();

        plugins.MapDelete("/publishers/{fingerprint}", async (HttpContext http, PluginTrustStore trust, string fingerprint) =>
            {
                await trust.RemoveAsync(await http.GetAccessScopeAsync(), fingerprint, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("plugin.publisher-key.removed").WithSummary("Stop trusting a publisher key added by an administrator (configured and built-in keys are read-only: 409).")
            .Produces(StatusCodes.Status204NoContent);

        plugins.MapPut("/package-policy", async (HttpContext http, PluginTrustStore trust) =>
                await ReadBoundedJsonAsync<PluginPackagePolicyRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await trust.SetPolicyAsync(await http.GetAccessScopeAsync(), request.AllowUnverified, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.package-policy.changed", "package policy").Accepts<PluginPackagePolicyRequest>("application/json")
            .WithSummary("Allow or refuse the installation of unsigned packages and packages of untrusted publishers.")
            .WithDescription("Refused (409) when the deployment requires trusted signatures (ContextIndex:Plugins:Signing:RequireTrustedSignature).")
            .Produces<PluginPackagePolicy>();

        plugins.MapGet("/licenses/{pluginId}", async (PluginLicenseService licenses, string pluginId, CancellationToken cancellationToken) =>
                Results.Ok(await licenses.GetAsync(pluginId, cancellationToken)))
            .WithSummary("The license file installed for a plugin and the license status the plugin reported.")
            .Produces<PluginLicenseInfo>();

        plugins.MapPut("/licenses/{pluginId}", async (HttpContext http, PluginLicenseService licenses, string pluginId, string? fileName) =>
            {
                var (content, problem) = await ReadBoundedBytesAsync(http, MaxLicenseBytes);
                if (problem is not null) return problem;
                return Results.Ok(await licenses.UploadAsync(await http.GetAccessScopeAsync(), pluginId, content!, fileName, http.RequestAborted));
            })
            .Audited("plugin.license.uploaded").WithMetadata(new RequestSizeLimitAttribute(MaxLicenseBytes))
            .Accepts<Stream>("application/json", "application/octet-stream")
            .WithSummary("Install (or replace) the license file of a plugin; the plugin re-checks its license immediately.")
            .WithDescription("The body is the license file issued by the plugin's publisher (at most 64 KB). The host checks that it is a license for this plugin; " +
                             "the plugin verifies its signature, installation binding and validity.")
            .Produces<PluginLicenseInfo>();

        plugins.MapDelete("/licenses/{pluginId}", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                Results.Ok(await licenses.RemoveAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .Audited("plugin.license.removed").WithSummary("Remove the license file of a plugin (the plugin's data is kept).")
            .Produces<PluginLicenseInfo>();

        // ---------------------------------------------------------------- licensing v2: licenses list, seats, settings
        plugins.MapGet("/licenses", async (PluginLicenseService licenses, CancellationToken cancellationToken) =>
                Results.Ok(await licenses.ListAsync(cancellationToken)))
            .WithSummary("Every installed plugin license with its lifecycle state (valid, expiring-soon, grace, expired, seat-not-activated, email-mismatch, ...).")
            .Produces<IReadOnlyList<PluginLicenseEntry>>();

        plugins.MapPost("/licenses/{pluginId}/seats/claim", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                await ReadBoundedJsonAsync<SeatClaimRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await licenses.ClaimSeatAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.seat-activated").Accepts<SeatClaimRequest>("application/json")
            .WithSummary("Activate a reserved seat of a format-2 license locally (offline activation only; otherwise reserved seats are claimed online).")
            .WithDescription("Refused unless the server allows offline activation (ContextIndex:Plugins:Licensing:AllowOfflineActivation, off by default) and the " +
                             "publisher issued the license for offline use. The seat e-mail must belong to an enabled account of this installation.")
            .Produces<PluginLicenseInfo>();

        plugins.MapPost("/licenses/{pluginId}/seats/request", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                await ReadBoundedJsonAsync<SeatActivationBody>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => File(await licenses.CreateActivationRequestAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.seat-request-exported").Accepts<SeatActivationBody>("application/json")
            .WithSummary("Export a seat activation request (.ciseatreq) signed with the installation key, for the publisher.")
            .WithDescription("Offline activation only (server setting ContextIndex:Plugins:Licensing:AllowOfflineActivation and a license issued for offline use, " +
                             "by arrangement with the publisher): send the file to the publisher, then import the seat certificate (.ciseat) you receive. " +
                             "Seat replacement: attach the Base64 deactivation receipt of the released seat (replacesReceipt).")
            .Produces(StatusCodes.Status200OK, contentType: "application/json");

        plugins.MapPost("/licenses/{pluginId}/seats/activate-online", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                await ReadBoundedJsonAsync<SeatActivationBody>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await licenses.ActivateOnlineAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.seat-activated-online").Accepts<SeatActivationBody>("application/json")
            .WithSummary("Activate a seat online through the license service the license names (serviceUrl): request out, seat certificate back.")
            .WithDescription("Seat activation needs an internet connection: the request, signed with the installation key, carries this machine's hardware " +
                             "binding (salted component hashes, never hardware values); the certificate that comes back is checked against the request. A reserved " +
                             "seat is claimed with its number (seat). No connection: 400 with the reason, retried before (time limit and attempts: " +
                             "ContextIndex:Plugins:Licensing).")
            .Produces<PluginLicenseInfo>();

        plugins.MapPost("/licenses/{pluginId}/seats/transfer", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                await ReadBoundedJsonAsync<SeatActivationBody>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await licenses.ActivateOnlineAsync(await http.GetAccessScopeAsync(), pluginId, request with { Transfer = true }, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.seat-transferred").Accepts<SeatActivationBody>("application/json")
            .WithSummary("Move this installation's seat that is bound to other hardware (state hardware-changed) to this machine, online.")
            .WithDescription("The publisher's license service revokes the old hardware binding and counts the transfer against the subscription's transfer limit " +
                             "(refused with transfer-limit-reached and the date of the next possible transfer).")
            .Produces<PluginLicenseInfo>();

        plugins.MapPut("/licenses/{pluginId}/seats/certificate", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
            {
                var (content, problem) = await ReadBoundedBytesAsync(http, SeatCertificateMaxBytes);
                if (problem is not null) return problem;
                return Results.Ok(await licenses.ImportSeatCertificateAsync(await http.GetAccessScopeAsync(), pluginId, content!, http.RequestAborted));
            })
            .Audited("plugin.license.seat-certificate-imported").Accepts<Stream>("application/json", "application/octet-stream")
            .WithSummary("Import a seat certificate (.ciseat) from the publisher; the plugin re-checks its license immediately.")
            .WithDescription("Offline activation only (see the activation request). Refused when the certificate is for another installation, " +
                             "exceeds the license's seats, is revoked, or its " +
                             "signature does not verify with a trusted publisher key. A newer certificate replaces the older one of the same installation (or server).")
            .Produces<PluginLicenseInfo>();

        plugins.MapPost("/licenses/{pluginId}/seats/deactivate", async (HttpContext http, PluginLicenseService licenses, string pluginId) =>
                await ReadBoundedJsonAsync<SeatDeactivationBody>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => File(await licenses.DeactivateSeatAsync(await http.GetAccessScopeAsync(), pluginId, request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.seat-deactivated").Accepts<SeatDeactivationBody>("application/json")
            .WithSummary("Release this installation's seat and download the signed deactivation receipt (.ciseatrcpt) for the publisher.")
            .WithDescription("The plugin stops using the seat immediately; its data is kept. The release is reported to the license service when the license names " +
                             "one (online=false: not; the receipt can be sent later).")
            .Produces(StatusCodes.Status200OK, contentType: "application/json");

        plugins.MapGet("/licenses/{pluginId}/seats/receipts/{receiptId}", async (HttpContext http, PluginLicenseService licenses, string pluginId, string receiptId) =>
                File(await licenses.GetReceiptAsync(await http.GetAccessScopeAsync(), pluginId, receiptId, http.RequestAborted)))
            .WithSummary("Download a deactivation receipt created earlier (to send it to the publisher again).")
            .Produces(StatusCodes.Status200OK, contentType: "application/json");

        plugins.MapGet("/license-settings", async (HttpContext http, PluginLicenseService licenses) =>
                Results.Ok(await licenses.GetSettingsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("License settings: the expiry warning period and the rule matching license e-mails with accounts, with the selectable accounts.")
            .Produces<PluginLicenseSettings>();

        plugins.MapPut("/license-settings", async (HttpContext http, PluginLicenseService licenses) =>
                await ReadBoundedJsonAsync<PluginLicenseOptions>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await licenses.SetSettingsAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.license.settings-changed", "license settings").Accepts<PluginLicenseOptions>("application/json")
            .WithSummary("Change the license settings (expiryWarningDays 1-365, emailRule any-administrator or specific-user with userId).")
            .Produces<PluginLicenseSettings>();
        // The generic extension points of plugin API 1.3, the plugin catalog, the feature map and the branding assets.
        app.MapExtensionPoints();
        // The ContextIndex Cloud client (release switch ContextIndex:Commerce:Enabled, off by default).
        app.MapCloud();
        // The plugin data store of plugin API 1.6: usage, quota, export and delete per plugin and project.
        app.MapPluginData();
        return app;
    }

    /// <summary>Problem code of package uploads while installing plugins is not available (<see cref="Infrastructure.Configuration.PluginOptions.PackageInstallAvailable"/>).</summary>
    public const string InstallUnavailableCode = "plugin-install-unavailable";

    /// <summary>409 problem for package uploads while no plugins are published; links the release page unless support links are turned off.</summary>
    private static IResult InstallUnavailable(HttpContext http)
    {
        var options = http.RequestServices.GetRequiredService<Infrastructure.Configuration.ContextIndexOptions>();
        var releases = options.Support.Enabled ? Infrastructure.Updates.ReleasesPage.Resolve(options.Updates, Core.Versioning.ProductInfo.Current) : null;
        var extensions = new Dictionary<string, object?> { ["code"] = InstallUnavailableCode };
        if (releases is not null) extensions["releasesUrl"] = releases.AbsoluteUri;
        return Results.Problem("Installing plugins is not available yet. New plugins will be announced on the release page.",
            statusCode: StatusCodes.Status409Conflict, title: "Plugin installation not available", extensions: extensions);
    }

    /// <summary>Reads a raw request body of at most <paramref name="max"/> bytes; larger bodies are rejected with 413.</summary>
    private static async Task<(byte[]? Value, IResult? Problem)> ReadBoundedBytesAsync(HttpContext http, int max)
    {
        if (http.Request.ContentLength > max) return (null, TooLarge(max));
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await http.Request.Body.ReadAsync(chunk, http.RequestAborted)) > 0)
        {
            if (buffer.Length + read > max) return (null, TooLarge(max));
            buffer.Write(chunk, 0, read);
        }
        return buffer.Length == 0
            ? (null, Results.Problem("A request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"))
            : (buffer.ToArray(), null);

        static IResult TooLarge(int max) => Results.Problem($"The request body must not exceed {max / 1024} KB.",
            statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request too large");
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

public sealed record PublisherKeyPreviewRequest(string? PublicKey);

public sealed record PluginPackagePolicyRequest(bool AllowUnverified);
