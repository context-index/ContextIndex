// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Api;

public static class HttpAccess
{
    /// <summary>Resolves the caller's permissions (cached per request).</summary>
    public static async Task<AccessScope> GetAccessScopeAsync(this HttpContext context)
    {
        if (context.Items.TryGetValue(typeof(AccessScope), out var cached) && cached is AccessScope scope) return scope;
        var resolver = context.RequestServices.GetRequiredService<IAccessScopeResolver>();
        scope = await resolver.ResolveAsync(context.User, context.RequestAborted);
        context.Items[typeof(AccessScope)] = scope;
        return scope;
    }
}

/// <summary>
/// Administrative endpoints: re-checks administrator permission resolved from the database (not from cookie role
/// claims) for every request, so demoted or disabled administrators lose access immediately.
/// </summary>
public sealed class AdministratorScopeFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var scope = await context.HttpContext.GetAccessScopeAsync();
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey)
        {
            // A refused administrative request is security-relevant (a demoted administrator, a probing account): audited with the route.
            if (context.HttpContext.RequestServices.GetService<Core.Auditing.IAuditLog>() is { } audit)
                await audit.WriteAsync(new Core.Auditing.AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = "access.denied", Success = false,
                    Target = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}", Details = "administrator permission required",
                }, CancellationToken.None);
            return Results.Problem("Administrator permission is required.", statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
        }
        return await next(context);
    }
}

/// <summary>
/// Database infrastructure (connectors, the management database, project databases): state-changing requests with an API key are refused
/// unless <c>ContextIndex:Api:AllowInfrastructureWithApiKeys</c> is on. Browser sessions of administrators and the command-line tool on
/// the server are not affected; reading is not affected. A refusal is audited like any refused administrative request.
/// </summary>
public sealed class InfrastructureApiKeyFilter(Infrastructure.Configuration.ContextIndexOptions options) : IEndpointFilter
{
    public const string Message = "Changing database connectors and project databases with an API key is turned off on this server " +
                                  "(ContextIndex:Api:AllowInfrastructureWithApiKeys). Use a browser session or the command-line tool on the server.";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!options.Api.AllowInfrastructureWithApiKeys && !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method))
        {
            var scope = await http.GetAccessScopeAsync();
            if (scope.ApiKeyId is not null)
            {
                if (http.RequestServices.GetService<Core.Auditing.IAuditLog>() is { } audit)
                    await audit.WriteAsync(new Core.Auditing.AuditEvent
                    {
                        Actor = scope.DisplayName, ActorId = scope.UserId, Action = "access.denied", Success = false,
                        Target = $"{http.Request.Method} {http.Request.Path}", Details = "API keys may not change database infrastructure (ContextIndex:Api:AllowInfrastructureWithApiKeys is off)",
                    }, CancellationToken.None);
                return Results.Problem(Message, statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
            }
        }
        return await next(context);
    }
}

/// <summary>Rejects requests with oversized repeated query parameters (e.g. hundreds of project= or kind= values).</summary>
public sealed class QueryArrayLimitFilter : IEndpointFilter
{
    public const int MaxValuesPerParameter = 50;

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        foreach (var (key, values) in context.HttpContext.Request.Query)
        {
            if (values.Count > MaxValuesPerParameter)
                return ValueTask.FromResult<object?>(Results.Problem($"At most {MaxValuesPerParameter} values are allowed for '{key}'.",
                    statusCode: StatusCodes.Status400BadRequest, title: "Invalid request"));
        }
        return next(context);
    }
}

/// <summary>Maps domain exceptions to RFC 7807 problem responses.</summary>
public sealed class DomainExceptionFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ValidationException ex)
        {
            var errors = ex.Errors.ToDictionary(e => e.Key, e => e.Value);
            return Results.ValidationProblem(errors, detail: ApiProblems.FirstError(errors), title: "Validation failed");
        }
        catch (AmbiguousEntityException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Ambiguous entity",
                extensions: new Dictionary<string, object?> { ["candidates"] = ex.Candidates });
        }
        catch (Infrastructure.Storage.CreateDatabasePrivilegeMissingException ex)
        {
            // A PostgreSQL role without CREATEDB: never saved for first use, never the default, never the management database.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Database creation privilege missing",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "create-database-privilege-missing", ["role"] = ex.Role, ["fix"] = ex.Fix,
                    ["reasons"] = ex.Report?.BlockingProblems() ?? [ex.Message],
                });
        }
        catch (Core.Storage.StorageProvisioningUnavailableException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Project database unavailable",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "storage-unavailable", ["reasons"] = ex.Reasons,
                    ["fallbackProvider"] = ex.FallbackProvider is { } fallback ? fallback.ToString().ToLowerInvariant() : null,
                });
        }
        catch (Core.Storage.ProjectStorageUnavailableException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: "Project database unavailable",
                extensions: new Dictionary<string, object?> { ["code"] = "project-database-unavailable", ["projectId"] = ex.ProjectId });
        }
        catch (NotFoundException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }
        catch (AccessDeniedException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
        }
        catch (ArgumentException ex) when (SafeErrors.IsUserFacing(ex))
        {
            // A validation problem naming the parameter when the message or ParamName identifies one ("groupBy must be one of ...").
            return ApiProblems.FromArgumentException(context.HttpContext, ex);
        }
        catch (Infrastructure.Extensions.PluginCatalogLockedException ex)
        {
            // A catalog setting set by the configuration (or the address in the official container): administrators cannot change it.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Catalog setting locked",
                extensions: new Dictionary<string, object?> { ["code"] = Infrastructure.Extensions.PluginCatalogLockedException.Code, ["setting"] = ex.Setting, ["reason"] = ex.Reason });
        }
        catch (Infrastructure.Extensions.PluginCatalogStaleException ex)
        {
            // The download does not match the signed catalog, also after the catalog was loaded again: refresh the catalog and try again.
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Catalog out of date",
                extensions: new Dictionary<string, object?> { ["code"] = Infrastructure.Extensions.PluginCatalogStaleException.Code, ["pluginId"] = ex.PluginId });
        }
        catch (InvalidOperationException ex) when (SafeErrors.IsUserFacing(ex))
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Conflict");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException && !context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            // Framework/library exceptions can contain SQL, paths or internals: log them, return a generic message.
            context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?.CreateLogger<DomainExceptionFilter>()
                .LogError(ex, "Unexpected error in {Path}", LogText.OneLine(context.HttpContext.Request.Path));
            return Results.Problem(SafeErrors.GenericMessage, statusCode: StatusCodes.Status500InternalServerError, title: "Unexpected error");
        }
    }
}

/// <summary>
/// CSRF protection for cookie-authenticated state-changing API calls: such requests must carry the custom
/// header <c>X-Requested-With: ContextIndex</c> (cannot be sent cross-site without a CORS preflight, and CORS is not enabled).
/// Only API-key and bearer-token requests (credentials a browser never attaches by itself) are exempt.
/// </summary>
public sealed class CsrfHeaderFilter : IEndpointFilter
{
    /// <summary>Endpoint metadata marking endpoints whose state-changing requests need the header (documented in OpenAPI).</summary>
    public sealed class Metadata;

    public const string HeaderName = "X-Requested-With";
    public const string HeaderValue = "ContextIndex";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        // Only credentials that browsers never attach automatically (API keys, bearer tokens) are exempt; every other
        // principal (cookie, unknown or missing authentication method) must send the header.
        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !HttpMethods.IsOptions(http.Request.Method)
            && !IsNonAmbientCredential(http)
            && !string.Equals(http.Request.Headers[HeaderName], HeaderValue, StringComparison.Ordinal))
        {
            return Results.Problem($"Missing {HeaderName}: {HeaderValue} header.", statusCode: StatusCodes.Status403Forbidden, title: "CSRF check failed");
        }
        return await next(context);
    }

    private static bool IsNonAmbientCredential(HttpContext http) =>
        http.User.Identity?.IsAuthenticated == true
        && http.User.FindFirst(ContextIndexClaims.AuthMethod)?.Value is "api_key" or "oauth";
}
