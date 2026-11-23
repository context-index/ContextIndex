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

        plugins.MapPost("/approvals", async (HttpContext http, PluginAdministrationService service) =>
                await ReadBoundedJsonAsync<ApprovePluginRequest>(http) switch
                {
                    (_, { } problem) => problem,
                    ({ } request, _) => Results.Ok(await service.ApproveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)),
                    _ => Results.Problem("A JSON request body is required.", statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"),
                })
            .Audited("plugin.approved").Accepts<ApprovePluginRequest>("application/json")
            .WithSummary("Approve a discovered plugin and activate it (analyzer plugins immediately; connector and embedding plugins after a restart).")
            .WithDescription("Path, SHA-256 and manifest SHA-256 must equal the values currently on disk and confirmPluginId must equal the plugin id. " +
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

        var pluginOptions = app.ServiceProvider.GetRequiredService<Infrastructure.Configuration.PluginOptions>();
        var maxPackageBytes = Math.Clamp(pluginOptions.MaxPackageSizeMegabytes, 1, 512) * 1024L * 1024;
        plugins.MapPost("/packages", async (HttpContext http, PluginPackageInstaller installer, string? fileName) =>
            {
                // Checked before the body is read: nothing is received, validated or audited while installation is not offered.
                if (!pluginOptions.PackageInstallAvailable) return InstallUnavailable(http);
                if (http.Request.ContentLength > maxPackageBytes)
                    return Results.Problem($"The package must not exceed {maxPackageBytes / (1024 * 1024)} MB.", statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request too large");
                return Results.Ok(await installer.InstallAsync(await http.GetAccessScopeAsync(), http.Request.Body, fileName, allowUnverifiedOverride: false, http.RequestAborted));
            })
            .Audited("plugin.package.installed").WithMetadata(new RequestSizeLimitAttribute(maxPackageBytes))
            .Accepts<Stream>("application/vnd.contextindex.plugin-package", "application/zip", "application/octet-stream")
            .WithSummary("Install or update a plugin package (.cipkg) without a restart; the package must then be approved to run.")
            .WithDescription("The request body is the package file (ZIP). It is validated completely (paths, file types, sizes, manifest, host compatibility, " +
                             "publisher signature, package policy) before it is moved into <plugins>/<plugin id>/. An update keeps the running version active until the " +
                             "new version is approved; approving swaps it without a restart. Rejections return 400 and are audited. " +
                             "While no plugins are published (ContextIndex:Plugins:PackageInstallAvailable is off, the default) the endpoint returns 409 " +
                             "with the problem code plugin-install-unavailable and, when known, the release page (releasesUrl) where new plugins are announced.")
            .Produces<PluginInstallResult>();

        plugins.MapDelete("/packages/{pluginId}", async (HttpContext http, PluginPackageInstaller installer, string pluginId) =>
                Results.Ok(await installer.UninstallAsync(await http.GetAccessScopeAsync(), pluginId, http.RequestAborted)))
            .Audited("plugin.package.uninstalled").WithSummary("Remove an installed plugin: revoke its approvals, deactivate it without a restart and delete its package folder.")
            .WithDescription("Plugins contributing source connectors or embedding providers stay active until a restart. The plugin's license and protected data are kept.")
            .Produces<PluginActionResult>();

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
