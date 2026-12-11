// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
        admin.MapGet("/policy", async (HttpContext http, ClientAgentPolicyService policies) => Results.Ok(await policies.GetAsync(http.RequestAborted)))
            .WithSummary("The client agent policy: on or off, who may use it, quotas and limits, exclusions, secret scan, code and token lifetimes, personal indexing, updates.")
            .Produces<ClientAgentPolicy>();
        admin.MapPut("/policy", async (HttpContext http, IClientAgentDashboard dashboard, ClientAgentPolicy policy) =>
                Results.Ok(await dashboard.SavePolicyAsync(await http.GetAccessScopeAsync(), policy, http.RequestAborted)))
            .Audited("agent.policy-changed")
            .WithSummary("Replace the client agent policy (validated; field errors name the property to change; audited old → new).")
            .Produces<ClientAgentPolicy>();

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
