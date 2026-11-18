using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Http;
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
        if (!scope.IsAdministrator || scope.ApiKeyId is not null)
            return Results.Problem("Administrator permission is required.", statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
        return await next(context);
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
            return Results.ValidationProblem(ex.Errors.ToDictionary(e => e.Key, e => e.Value), title: "Validation failed");
        }
        catch (AmbiguousEntityException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Ambiguous entity",
                extensions: new Dictionary<string, object?> { ["candidates"] = ex.Candidates });
        }
        catch (NotFoundException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound, title: "Not found");
        }
        catch (AccessDeniedException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest, title: "Invalid request");
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Conflict");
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
