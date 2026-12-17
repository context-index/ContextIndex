// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.RateLimiting;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Security;
using ContextIndex.Modules.ClientSync;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextIndex.Api;

/// <summary>A new enrollment code for the client agent.</summary>
/// <param name="Purpose">interactive (default: typed or pasted, valid for minutes) or installer (handed to an installer, valid for days).</param>
public sealed record CreateEnrollmentCodeRequest(string? Purpose = null);

/// <summary>A new enrollment code; the code is returned only this once.</summary>
/// <param name="Id">The code's id (to withdraw it).</param>
/// <param name="Code">The one-time code (XXXX-XXXX-XXXX).</param>
/// <param name="Purpose">interactive or installer.</param>
/// <param name="ExpiresAt">When the code expires unless it is used before.</param>
/// <param name="EnrollCommand">The command that connects the agent with this code.</param>
public sealed record EnrollmentCodeResponse(Guid Id, string Code, string Purpose, DateTimeOffset ExpiresAt, string EnrollCommand);

/// <summary>A user's own storage quota for the client agent.</summary>
/// <param name="QuotaBytes">The quota in bytes (1 MB to 100 TB), or null for the policy's quota per user.</param>
public sealed record SetAreaQuotaRequest(long? QuotaBytes);

/// <summary>A new name of a client agent device.</summary>
/// <param name="Name">1-64 characters.</param>
public sealed record RenameAgentDeviceRequest(string Name);

/// <summary>One download of the client agent for the signed-in user.</summary>
/// <param name="FileName">The package file (contextindex-agent-&lt;version&gt;-&lt;platform&gt;.&lt;type&gt;).</param>
/// <param name="Os">windows, macos or linux.</param>
/// <param name="RuntimeIdentifier">win-x64, osx-arm64, linux-x64 or linux-arm64.</param>
/// <param name="Kind">archive, msi, pkg, deb or rpm.</param>
/// <param name="SizeBytes">The size (null for a link to the release).</param>
/// <param name="Sha256">The SHA-256 from the release's SHA256SUMS.txt (null for a link to the release).</param>
/// <param name="Url">Where to download it: this server (/api/v1/account/agent/downloads/{fileName}) or the release.</param>
public sealed record AgentDownloadInfo(string FileName, string Os, string RuntimeIdentifier, string Kind, long? SizeBytes, string? Sha256, string Url);

/// <summary>The client agent downloads of the signed-in user.</summary>
/// <param name="Version">The agent version (the server's).</param>
/// <param name="Source">server (the server's mirror) or release (links to the GitHub release: no mirror yet).</param>
/// <param name="SignatureVerified">The mirror's SHA256SUMS.txt carries the owner's verified signature.</param>
/// <param name="ChecksumsUrl">SHA256SUMS.txt of the packages.</param>
/// <param name="Server">The server address the agent connects to (for the settings file and the commands).</param>
public sealed record AgentDownloadsResponse(string Version, string Source, bool SignatureVerified, IReadOnlyList<AgentDownloadInfo> Files, string ChecksumsUrl, string Server);

/// <summary>The device token authentication of the client agent (<c>Authorization: Bearer cid_...</c>, accepted only on <c>/api/agent/v1</c>).</summary>
public static class DeviceTokenAuthentication
{
    public const string Scheme = "DeviceToken";

    /// <summary>The authentication method claim of a device principal.</summary>
    public const string AuthMethod = "device";

    /// <summary>The device token of the request (<c>Authorization: Bearer cid_...</c>), or null.</summary>
    public static string? ExtractToken(IHeaderDictionary headers)
    {
        var authorization = headers.Authorization.ToString();
        return authorization.StartsWith("Bearer " + ClientAgentProtocol.DeviceTokenPrefix, StringComparison.Ordinal) ? authorization["Bearer ".Length..].Trim() : null;
    }

    /// <summary>The authenticated device of the request (set by the handler).</summary>
    public static AgentAuthentication? Device(HttpContext context) =>
        context.Items.TryGetValue(typeof(AgentAuthentication), out var value) ? value as AgentAuthentication : null;
}

/// <summary>
/// Authenticates client agent devices by their device token against the database on every request (a revocation or a disabled owner takes
/// effect with the next request). Outside the agent protocol a device token is refused (401), so a device never reads knowledge, MCP or
/// administration endpoints.
/// </summary>
public sealed class DeviceTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AgentDeviceService devices)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string FailureKey = "contextindex:device-failure";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = DeviceTokenAuthentication.ExtractToken(Request.Headers);
        if (token is null) return AuthenticateResult.NoResult();
        if (!Request.Path.StartsWithSegments(ClientAgentProtocol.BasePath))
        {
            Context.Items[FailureKey] = ClientAgentErrorCodes.InvalidToken;
            return AuthenticateResult.Fail("Device tokens are accepted only by the client agent protocol.");
        }
        var result = await devices.AuthenticateAsync(token, Context.Connection.RemoteIpAddress?.ToString(), Context.RequestAborted);
        if (result.Authentication is not { } authentication)
        {
            Context.Items[FailureKey] = result.FailureCode;
            return AuthenticateResult.Fail(result.FailureReason ?? "Invalid device token.");
        }
        Context.Items[typeof(AgentAuthentication)] = authentication;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, authentication.Owner.Id),
            new(ClaimTypes.Name, authentication.Owner.UserName),
            new(ContextIndexClaims.AuthMethod, DeviceTokenAuthentication.AuthMethod),
            new(ContextIndexClaims.Channel, Core.Auditing.AuditChannels.Agent),
            new(ContextIndexClaims.DeviceId, authentication.Device.Id.ToString()),
        };
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }

    /// <summary>401 with a <c>WWW-Authenticate</c> challenge and a problem body whose <c>code</c> tells the agent whether to stop (device-revoked).</summary>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var code = Context.Items.TryGetValue(FailureKey, out var value) && value is string failure ? failure : ClientAgentErrorCodes.InvalidToken;
        Response.Headers.WWWAuthenticate = "Bearer realm=\"ContextIndex\", error=\"invalid_token\", error_description=\"The device token is invalid or revoked.\"";
        await Results.Problem(code == ClientAgentErrorCodes.DeviceRevoked ? "The device was revoked. Enroll the agent again." : "The device token is invalid or revoked.",
            statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", extensions: new Dictionary<string, object?> { ["code"] = code }).ExecuteAsync(Context);
    }
}

/// <summary>
/// Enrollment attempts per enrollment-code prefix (the first group of the code), in addition to the per-address limit of the endpoint: the
/// address limit is sized for many employees behind one corporate address, this one stops guessing around one code from many addresses.
/// </summary>
public sealed class AgentEnrollThrottle : IDisposable
{
    private readonly PartitionedRateLimiter<string> limiter;

    public AgentEnrollThrottle(int permitLimit, TimeSpan window) =>
        limiter = PartitionedRateLimiter.Create<string, string>(prefix => RateLimitPartition.GetFixedWindowLimiter(prefix,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, permitLimit), Window = window, QueueLimit = 0 }));

    /// <summary>True when an attempt with this code may proceed; otherwise the time to wait.</summary>
    public bool TryAcquire(string? code, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        var normalized = EnrollmentCodes.Normalize(code);
        var prefix = normalized is null ? "malformed" : normalized[..EnrollmentCodes.PrefixLength];
        using var lease = limiter.AttemptAcquire(prefix);
        if (lease.IsAcquired) return true;
        retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : TimeSpan.FromMinutes(1);
        return false;
    }

    public void Dispose() => limiter.Dispose();
}

/// <summary>Turns client agent refusals into problem responses with the protocol's <c>code</c>.</summary>
public sealed class ClientAgentProblemFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ClientAgentException ex)
        {
            return Problem(ex);
        }
    }

    public static IResult Problem(ClientAgentException ex) =>
        Results.Problem(ex.Message, statusCode: ex.Status, title: ex.Status switch
        {
            StatusCodes.Status400BadRequest => "Invalid request",
            StatusCodes.Status403Forbidden => "Forbidden",
            StatusCodes.Status409Conflict => "Conflict",
            _ => "Refused",
        }, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
}

/// <summary>Every request of a device: the device is authenticated and its owner may use the client agent now (policy on, owner allowed).</summary>
public sealed class AgentDeviceFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (DeviceTokenAuthentication.Device(http) is not { } device) return Results.Problem("A device token is required.", statusCode: StatusCodes.Status401Unauthorized);
        await http.RequestServices.GetRequiredService<AgentDeviceService>().EnsureAllowedAsync(device, http.RequestAborted);
        return await next(context);
    }
}

/// <summary>
/// The client agent: the agent protocol under <c>/api/agent/v1</c> (enrollment, handshake, token rotation and sign-out; a machine protocol with
/// versioned routes, not part of the OpenAPI document; see the developer guide), the user's enrollment codes and devices under
/// <c>/api/v1/account/agent</c> and the administrators' device list under <c>/api/v1/admin/client-agents</c> (metadata only).
/// </summary>
public static class ClientAgentEndpoints
{
    /// <summary>The rate policy of enrollment (per client address, sized for many employees behind one address).</summary>
    public const string EnrollRateLimitPolicy = "agent-enroll";

    /// <summary>The rate policy of the device requests (a token bucket per device).</summary>
    public const string RateLimitPolicy = "agent";

    public static IEndpointRouteBuilder MapClientAgentApi(this IEndpointRouteBuilder app)
    {
        MapAgentProtocol(app);
        MapAccount(app);
        MapAdministration(app);
        return app;
    }

    private static void MapAgentProtocol(IEndpointRouteBuilder app)
    {
        var agent = app.MapGroup(ClientAgentProtocol.BasePath).ExcludeFromDescription()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<ClientAgentProblemFilter>();

        agent.MapPost(ClientAgentProtocol.Routes.Enroll, async (HttpContext http, AgentDeviceService devices, AgentEnrollThrottle throttle, AgentEnrollRequest request) =>
            {
                if (!throttle.TryAcquire(request.Code, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return Results.Problem("Too many requests. Wait before retrying.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests",
                        type: ApiProblems.TooManyRequestsType);
                }
                return Results.Ok(await devices.EnrollAsync(request, http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted));
            })
            .AllowAnonymous().RequireRateLimiting(EnrollRateLimitPolicy).Audited("agent.device-enrolled");

        // Browser connect (no code): the agent starts a request and polls; a signed-in user approves it on /account/agent/connect. Starting is
        // limited per address like enrollment; polling is limited by the request's interval (slow-down) and the per-address agent bucket.
        agent.MapPost(ClientAgentProtocol.Routes.Connect, async (HttpContext http, AgentConnectService connect, Infrastructure.Configuration.ContextIndexOptions options,
                AgentConnectStartRequest request) =>
                Results.Ok(await connect.StartAsync(request, http.Connection.RemoteIpAddress?.ToString(), ServerAddress(http, options) + ClientAgentProtocol.ConnectPagePath,
                    http.RequestAborted)))
            .AllowAnonymous().RequireRateLimiting(EnrollRateLimitPolicy);
        agent.MapPost(ClientAgentProtocol.Routes.ConnectPoll, async (HttpContext http, AgentConnectService connect, AgentConnectPollRequest request) =>
                Results.Ok(await connect.PollAsync(request, http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted)))
            .AllowAnonymous().RequireRateLimiting(RateLimitPolicy);

        var device = agent.MapGroup("").RequireAuthorization(Policies.AgentDevice).AddEndpointFilter<AgentDeviceFilter>().RequireRateLimiting(RateLimitPolicy);
        device.MapPost(ClientAgentProtocol.Routes.Hello, async (HttpContext http, AgentDeviceService devices, AgentHelloRequest request) =>
            Results.Ok(await devices.HelloAsync(DeviceTokenAuthentication.Device(http)!, request, http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted)));
        device.MapPost(ClientAgentProtocol.Routes.TokenConfirm, async (HttpContext http, AgentDeviceService devices, AgentTokenConfirmRequest request) =>
            {
                await devices.ConfirmTokenAsync(DeviceTokenAuthentication.Device(http)!, request, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.token-rotated");
        device.MapPost(ClientAgentProtocol.Routes.Logout, async (HttpContext http, AgentDeviceService devices) =>
            {
                await devices.LogoutAsync(DeviceTokenAuthentication.Device(http)!, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.device-revoked");
    }

    private static void MapAccount(IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/api/v1/account/agent").AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<ClientAgentProblemFilter>()
            .AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Client agent").WithProblemResponses();

        account.MapPost("/codes", async (HttpContext http, AgentDeviceService devices, Infrastructure.Configuration.ContextIndexOptions options, CreateEnrollmentCodeRequest? request) =>
            {
                var groups = http.User.FindAll("groups").Concat(http.User.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();
                var created = await devices.CreateCodeAsync(await http.GetAccessScopeAsync(), null, request?.Purpose, groups, http.RequestAborted);
                return Results.Ok(Response(created, ServerAddress(http, options)));
            })
            .RequireAuthorization(Policies.Interactive).Audited("agent.code-created")
            .WithSummary("Create a one-time enrollment code for the client agent (browser sessions only; the code is returned once).")
            .WithDescription("purpose interactive (default) is valid for the minutes of the client agent policy, installer for its days. The code works once, " +
                             "only for the caller, and only while the client agent policy is on and allows the caller.")
            .Produces<EnrollmentCodeResponse>();
        account.MapDelete("/codes/{id:guid}", async (HttpContext http, AgentDeviceService devices, Guid id) =>
            {
                await devices.RevokeCodeAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .RequireAuthorization(Policies.Write).Audited("agent.code-revoked")
            .WithSummary("Withdraw an unused enrollment code before it expires.").Produces(StatusCodes.Status204NoContent);
        account.MapGet("/devices", async (HttpContext http, AgentDeviceService devices, bool? includeRevoked) =>
                Results.Ok(await devices.ListDevicesAsync(await http.GetAccessScopeAsync(), false, includeRevoked ?? false, null, http.RequestAborted)))
            .RequireAuthorization(Policies.Write)
            .WithSummary("Your client agent devices: name, platform, agent version, last seen, how they were enrolled (revoked ones with includeRevoked=true).")
            .Produces<IReadOnlyList<AgentDeviceInfo>>();
        account.MapPatch("/devices/{id:guid}", async (HttpContext http, AgentDeviceService devices, Guid id, RenameAgentDeviceRequest request) =>
                Results.Ok(await devices.RenameDeviceAsync(await http.GetAccessScopeAsync(), id, request.Name, http.RequestAborted)))
            .RequireAuthorization(Policies.Write).Audited("agent.device-renamed")
            .WithSummary("Rename one of your client agent devices (audited old → new).").Produces<AgentDeviceInfo>();
        account.MapDelete("/devices/{id:guid}", async (HttpContext http, AgentDeviceService devices, Guid id) =>
            {
                await devices.RevokeDeviceAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .RequireAuthorization(Policies.Write).Audited("agent.device-revoked")
            .WithSummary("Revoke one of your client agent devices: its device token stops working with its next request.").Produces(StatusCodes.Status204NoContent);

        // Browser connect: the page /account/agent/connect shows the request of a user code and approves or denies it (browser sessions only).
        account.MapGet("/usage", async (HttpContext http, ClientAgentUsageReportService reports, int? days) =>
                Results.Ok(await reports.ForCallerAsync(await http.GetAccessScopeAsync(), days, http.RequestAborted)))
            .RequireAuthorization(Policies.Write)
            .WithSummary("Your client agent usage over the last days (default 30, at most the usage retention): computers, folders, storage, syncs, uploads and indexing time.")
            .Produces<ClientAgentOwnUsage>();

        account.MapGet("/connect/{userCode}", async (HttpContext http, AgentConnectService connect, string userCode) =>
                await connect.FindPendingAsync(await http.GetAccessScopeAsync(), userCode, http.RequestAborted) is { } request
                    ? Results.Ok(request)
                    : Results.Problem(Core.Text.ServiceMessages.AgentConnectUnknown, statusCode: StatusCodes.Status404NotFound, title: "Not found"))
            .RequireAuthorization(Policies.Interactive)
            .WithSummary("The waiting connect request of a client agent with this user code: device name, platform, agent version and address (browser sessions only).")
            .Produces<AgentConnectRequestInfo>();
        account.MapPost("/connect/{userCode}/approve", async (HttpContext http, AgentConnectService connect, string userCode) =>
                Results.Ok(await connect.ApproveAsync(await http.GetAccessScopeAsync(), userCode, Groups(http), http.RequestAborted)))
            .RequireAuthorization(Policies.Interactive).Audited("agent.connect-approved")
            .WithSummary("Approve a client agent's connect request: the agent becomes your device and receives its device token once (browser sessions only).")
            .WithDescription("Refused when the client agent is off or does not allow you, when you have the maximum number of devices, or when the code is unknown, " +
                             "expired or already decided.")
            .Produces<AgentConnectRequestInfo>();
        account.MapPost("/connect/{userCode}/deny", async (HttpContext http, AgentConnectService connect, string userCode) =>
                Results.Ok(await connect.DenyAsync(await http.GetAccessScopeAsync(), userCode, http.RequestAborted)))
            .RequireAuthorization(Policies.Interactive).Audited("agent.connect-denied")
            .WithSummary("Deny a client agent's connect request: the agent stops waiting and gets no device token (browser sessions only).")
            .Produces<AgentConnectRequestInfo>();

        // Downloads for the signed-in user: the packages of the server's mirror, else the links to the release.
        account.MapGet("/downloads", async (HttpContext http, IClientAgentDashboard dashboard, Infrastructure.ClientAgents.ClientAgentPackageService packages,
                Infrastructure.Configuration.ContextIndexOptions options) =>
            {
                await EnsureAvailableAsync(http, dashboard);
                return Results.Ok(Downloads(packages, ServerAddress(http, options)));
            })
            .RequireAuthorization(Policies.Write)
            .WithSummary("The client agent downloads for your computer: the packages on this server (with their SHA-256), else the links to the release.")
            .Produces<AgentDownloadsResponse>();
        account.MapGet("/downloads/{fileName}", async (HttpContext http, IClientAgentDashboard dashboard, Infrastructure.ClientAgents.ClientAgentPackageService packages,
                Core.Usage.FeatureUsageCounters? usage, string fileName) =>
            {
                await EnsureAvailableAsync(http, dashboard);
                if (fileName is Infrastructure.ClientAgents.ClientAgentPackageService.ChecksumsFileName && packages.Checksums() is { } sums)
                    return Results.File(sums, "text/plain; charset=utf-8", fileName);
                if (packages.Find(fileName) is not { } package)
                    return Results.Problem(Core.Text.ServiceMessages.AgentPackageNotFound, statusCode: StatusCodes.Status404NotFound, title: "Not found");
                usage?.Count(Core.Usage.FeatureUsageKeys.Feature, ClientAgentUsage.Download(package.File.FileName));
                return Results.File(package.Path, "application/octet-stream", package.File.FileName, enableRangeProcessing: true);
            })
            .RequireAuthorization(Policies.Write).Audited("agent.package-downloaded")
            .WithSummary("Download a client agent package (or SHA256SUMS.txt) from this server's mirror; the package is the release's file, never modified.")
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream");
    }

    private static IReadOnlyList<string> Groups(HttpContext http) =>
        http.User.FindAll("groups").Concat(http.User.FindAll("group")).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToList();

    private static async Task EnsureAvailableAsync(HttpContext http, IClientAgentDashboard dashboard)
    {
        var availability = await dashboard.AvailabilityAsync(await http.GetAccessScopeAsync(), Groups(http), http.RequestAborted);
        if (availability == ClientAgentAvailability.Available) return;
        throw new ClientAgentException(403, availability == ClientAgentAvailability.NotAllowed ? Core.ClientAgents.ClientAgentErrorCodes.NotAllowed
            : Core.ClientAgents.ClientAgentErrorCodes.PolicyDisabled, availability switch
        {
            ClientAgentAvailability.NotOffered => Core.Text.ServiceMessages.AgentNotAvailable,
            ClientAgentAvailability.Disabled => Core.Text.ServiceMessages.AgentPolicyDisabled,
            _ => Core.Text.ServiceMessages.AgentUserNotAllowed,
        });
    }

    /// <summary>The downloads of the server's mirror (download links on this server), else the links to the release of the server's version.</summary>
    public static AgentDownloadsResponse Downloads(Infrastructure.ClientAgents.ClientAgentPackageService packages, string server)
    {
        const string route = "/api/v1/account/agent/downloads/";
        if (packages.Mirror() is { Files.Count: > 0 } mirror)
            return new AgentDownloadsResponse(mirror.Version, "server", mirror.SignatureVerified,
                mirror.Files.Select(f => new AgentDownloadInfo(f.FileName, f.Os, f.RuntimeIdentifier, f.Kind, f.SizeBytes, f.Sha256, route + Uri.EscapeDataString(f.FileName)))
                    .ToList(), route + Infrastructure.ClientAgents.ClientAgentPackageService.ChecksumsFileName, server);
        var build = Core.Versioning.ProductInfo.Current;
        return new AgentDownloadsResponse(build.Version, "release", false,
            ClientAgentDownloads.For(build.Version, build.Repository, build.IsDevelopmentBuild)
                .Select(a => new AgentDownloadInfo(a.FileName, a.Os, a.RuntimeIdentifier, "archive", null, null, a.Url)).ToList(),
            ClientAgentDownloads.Checksums(build.Version, build.Repository, build.IsDevelopmentBuild), server);
    }

    private static void MapAdministration(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/client-agents").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<ClientAgentProblemFilter>().AddEndpointFilter<CsrfHeaderFilter>()
            .WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Client agent").WithProblemResponses();

        admin.MapGet("/devices", async (HttpContext http, AgentDeviceService devices, UserManager<ApplicationUser> users, string? user, bool? includeRevoked) =>
            {
                var owner = string.IsNullOrWhiteSpace(user) ? null : await IdentityEndpoints.ResolveUserIdAsync(users, user);
                return Results.Ok(await devices.ListDevicesAsync(await http.GetAccessScopeAsync(), true, includeRevoked ?? false, owner, http.RequestAborted));
            })
            .WithSummary("Every user's client agent devices (metadata only: owner, name, platform, agent version, enrolled, last seen, revoked).")
            .Produces<IReadOnlyList<AgentDeviceInfo>>();
        admin.MapDelete("/devices/{id:guid}", async (HttpContext http, AgentDeviceService devices, Guid id) =>
            {
                await devices.RevokeDeviceAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.device-revoked")
            .WithSummary("Revoke any user's client agent device: its device token stops working with its next request.").Produces(StatusCodes.Status204NoContent);
        admin.MapGet("/usage", async (HttpContext http, ClientAgentUsageReportService reports, int? days) =>
                Results.Ok(await reports.ForAllAsync(await http.GetAccessScopeAsync(), days, http.RequestAborted)))
            .WithSummary("Client agent usage per user and per team (identity-provider group) over the last days, with the total; numbers only, no folder names or content.")
            .Produces<ClientAgentUsageReport>();
        admin.MapGet("/policy", async (HttpContext http, ClientAgentPolicyService policies) => Results.Ok(await policies.GetAsync(http.RequestAborted)))
            .WithSummary("The client agent policy: on or off, who may use it, quotas and limits, exclusions, secret scan, code and token lifetimes, personal indexing, updates.")
            .Produces<ClientAgentPolicy>();
        admin.MapPut("/policy", async (HttpContext http, IClientAgentDashboard dashboard, ClientAgentPolicy policy) =>
                Results.Ok(await dashboard.SavePolicyAsync(await http.GetAccessScopeAsync(), policy, http.RequestAborted)))
            .Audited("agent.policy-changed")
            .WithSummary("Replace the client agent policy (validated; field errors name the property to change; audited old → new).")
            .Produces<ClientAgentPolicy>();

        // The server's mirror of the agent packages (plan ticket P2-05): fetched from the release of the server's version, or imported.
        admin.MapGet("/packages", (Infrastructure.ClientAgents.ClientAgentPackageService packages) => Results.Ok(packages.Status()))
            .WithSummary("The client agent packages on this server: version, source (fetched or imported), owner signature verified, files with SHA-256, fetch progress.")
            .Produces<Infrastructure.ClientAgents.AgentPackagesStatus>();
        admin.MapPost("/packages/fetch", async (HttpContext http, Infrastructure.ClientAgents.ClientAgentPackageService packages) =>
            {
                var caller = await http.GetAccessScopeAsync();
                return await PackageResultAsync(async () => Results.Accepted("/api/v1/admin/client-agents/packages",
                    await packages.StartFetchAsync(caller.DisplayName, caller.UserId)));
            })
            .Audited("agent.packages-fetch-started")
            .WithSummary("Fetch the client agent packages of this server's version from its release in the background (checked against SHA256SUMS.txt and, " +
                         "when published, the owner's signature; follow the progress with GET .../packages).")
            .Produces<Infrastructure.ClientAgents.AgentPackageFetchProgress>(StatusCodes.Status202Accepted);
        admin.MapPost("/packages/import", async (HttpContext http, Infrastructure.ClientAgents.ClientAgentPackageService packages) =>
            {
                var caller = await http.GetAccessScopeAsync();
                return await PackageResultAsync(async () => Results.Ok(await ImportAsync(http, packages, caller)));
            })
            .Audited("agent.packages-imported").WithMetadata(new RequestSizeLimitAttribute(MaxImportRequestBytes)).DisableAntiforgery()
            .WithSummary("Import client agent packages (offline sites): multipart/form-data with the release's SHA256SUMS.txt, optionally SHA256SUMS.txt.sig, and " +
                         "the contextindex-agent-<version>-<platform>.<type> files of this server's version. All files are verified before any is offered.")
            .Accepts<IFormFile>("multipart/form-data").Produces<Infrastructure.ClientAgents.AgentPackageMirror>();
        admin.MapDelete("/packages", async (HttpContext http, Infrastructure.ClientAgents.ClientAgentPackageService packages) =>
            {
                var caller = await http.GetAccessScopeAsync();
                await packages.RemoveAsync(caller.DisplayName, caller.UserId);
                return Results.NoContent();
            })
            .Audited("agent.packages-removed")
            .WithSummary("Remove the client agent packages from this server: users get the links to the release again.").Produces(StatusCodes.Status204NoContent);

        // Personal areas (metadata only, never names, paths or content) and the diagnostics panel.
        admin.MapGet("/areas", async (HttpContext http, PersonalAreaService areas) => Results.Ok(await areas.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Every user's personal area: projects, synced folders, devices, files, bytes, quota, last sync, suspension and offboarding (metadata only).")
            .Produces<IReadOnlyList<PersonalAreaMetadata>>();
        admin.MapGet("/areas/{user}", async (HttpContext http, PersonalAreaService areas, UserManager<ApplicationUser> users, string user) =>
                Results.Ok(await areas.GetAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), http.RequestAborted)))
            .WithSummary("One user's personal area (metadata only).").Produces<PersonalAreaMetadata>();
        admin.MapPost("/areas/{user}/suspend", async (HttpContext http, IClientAgentDashboard dashboard, UserManager<ApplicationUser> users, string user) =>
            {
                await dashboard.SuspendAreaAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.area-suspended")
            .WithSummary("Suspend a user's personal area: no sync and no new synced folder until it is resumed (its content stays searchable by its owner).")
            .Produces(StatusCodes.Status204NoContent);
        admin.MapPost("/areas/{user}/resume", async (HttpContext http, IClientAgentDashboard dashboard, UserManager<ApplicationUser> users, string user) =>
            {
                await dashboard.ResumeAreaAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.area-resumed")
            .WithSummary("Resume a suspended personal area (refused while the area of a deleted user waits for its deletion).")
            .Produces(StatusCodes.Status204NoContent);
        admin.MapDelete("/areas/{user}", async (HttpContext http, IClientAgentDashboard dashboard, UserManager<ApplicationUser> users, string user) =>
            {
                await dashboard.DeleteAreaAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.area-deleted")
            .WithSummary("Delete a user's personal area now: every personal project with its index, synced folders and uploaded content (devices stay enrolled).")
            .Produces(StatusCodes.Status204NoContent);
        admin.MapPut("/areas/{user}/quota", async (HttpContext http, IClientAgentDashboard dashboard, UserManager<ApplicationUser> users, string user,
                SetAreaQuotaRequest request) =>
            {
                await dashboard.SetAreaQuotaAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), request.QuotaBytes, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("agent.area-quota-changed")
            .WithSummary("Set a user's own storage quota instead of the policy's (quotaBytes null: the policy's quota again).")
            .Produces(StatusCodes.Status204NoContent);
        admin.MapGet("/diagnostics/devices/{id:guid}", async (HttpContext http, IClientAgentDashboard dashboard, Guid id) =>
                Results.Ok(await dashboard.DeviceDiagnosticsAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("Diagnostics of one device: last contact, token rotation, agent version, its folders' states and runs, sync sessions of 7 days, problems.")
            .Produces<ClientAgentDeviceDiagnostics>();
        admin.MapGet("/diagnostics/users/{user}", async (HttpContext http, IClientAgentDashboard dashboard, UserManager<ApplicationUser> users, string user) =>
                Results.Ok(await dashboard.UserDiagnosticsAsync(await http.GetAccessScopeAsync(), await AreaOwnerAsync(users, user), http.RequestAborted)))
            .WithSummary("Diagnostics of one user: account and policy, area, quota use, suspension and offboarding, devices, sync sessions of 7 days, problems.")
            .Produces<ClientAgentUserDiagnostics>();
    }

    /// <summary>The largest import request (several packages of up to the update download limit each).</summary>
    public const long MaxImportRequestBytes = 8L * 1024 * 1024 * 1024;

    private static async Task<IResult> PackageResultAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (Infrastructure.ClientAgents.AgentPackageException ex)
        {
            return Results.Problem(ex.Message, statusCode: ex.Status, title: ex.Status == StatusCodes.Status409Conflict ? "Conflict" : "Invalid request");
        }
    }

    /// <summary>Streams the parts of a multipart import into the staging folder (never buffered in memory), then verifies them together.</summary>
    private static async Task<Infrastructure.ClientAgents.AgentPackageMirror> ImportAsync(HttpContext http, Infrastructure.ClientAgents.ClientAgentPackageService packages,
        AccessScope caller)
    {
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var type) || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 and <= 200 } boundary)
            throw new Infrastructure.ClientAgents.AgentPackageException(400, Core.Text.ServiceMessages.AgentPackagesImportNeedsChecksums);
        await using var import = packages.BeginImport();
        var reader = new Microsoft.AspNetCore.WebUtilities.MultipartReader(boundary, http.Request.Body);
        while (await reader.ReadNextSectionAsync(http.RequestAborted) is { } section)
        {
            if (!Microsoft.Net.Http.Headers.ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) || disposition is null
                || !(disposition.FileName.HasValue || disposition.FileNameStar.HasValue))
                continue;
            var name = Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
            await import.AddAsync(name, section.Body, http.RequestAborted);
        }
        return await import.CompleteAsync(caller.DisplayName, caller.UserId, http.RequestAborted);
    }

    /// <summary>The owner of an area: a user by id or user name, else the id as given (the area of a deleted user outlives the account).</summary>
    private static async Task<string> AreaOwnerAsync(UserManager<ApplicationUser> users, string user)
    {
        var trimmed = (user ?? "").Trim();
        if (trimmed.Length == 0) throw new NotFoundException(Core.Text.ServiceMessages.AgentAreaNotFound);
        var found = await users.FindByIdAsync(trimmed) ?? await users.FindByNameAsync(trimmed);
        // An unknown user may still own an area (a deleted user whose area waits for its deletion): the id goes on to the service and the
        // audit target without line breaks, so a crafted value cannot forge log lines.
        return found?.Id ?? trimmed.Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
    }

    /// <summary>The server address an agent enrolls against: the public base URL, else the address of the request.</summary>
    public static string ServerAddress(HttpContext http, Infrastructure.Configuration.ContextIndexOptions options) =>
        !string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? options.PublicBaseUrl.TrimEnd('/') : $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}";

    public static EnrollmentCodeResponse Response(CreatedEnrollmentCode created, string server) =>
        new(created.Id, created.Code, created.Purpose, created.ExpiresAt, $"contextindex-agent enroll {server} --code {created.Code}");
}
