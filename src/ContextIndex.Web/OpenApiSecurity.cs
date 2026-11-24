using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Authorization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace ContextIndex.Web;

/// <summary>
/// Declares the authentication schemes in the OpenAPI document and attaches security requirements to every protected
/// operation, derived from the endpoint's authorization policies: knowledge endpoints accept API keys (header
/// <c>X-Api-Key</c> or <c>Authorization: Bearer cix_…</c>) and the browser session; management and administration
/// endpoints only the browser session. Anonymous endpoints get no requirement. Further schemes (e.g. OAuth 2.0 for
/// delegated MCP access) can be added to <see cref="ReadSchemes"/>/<see cref="SessionSchemes"/> and <see cref="AddSchemes"/>.
/// </summary>
public static class OpenApiSecurity
{
    public const string ApiKeyScheme = "ApiKey";
    public const string BearerScheme = "Bearer";
    public const string CookieScheme = "Cookie";

    /// <summary>Schemes accepted by read-only knowledge endpoints (policy <see cref="Policies.KnowledgeRead"/>).</summary>
    public static readonly List<string> ReadSchemes = [ApiKeyScheme, BearerScheme, CookieScheme];
    /// <summary>Schemes accepted by interactive (management/administration) endpoints.</summary>
    public static readonly List<string> SessionSchemes = [CookieScheme];

    private static readonly HashSet<string> SessionPolicies = [Policies.Interactive, Policies.Manage, Policies.Administrator];

    public static OpenApiOptions AddContextIndexSecurity(this OpenApiOptions options)
    {
        // The document describes the HTTP API; browser form endpoints (/account/*, /culture/*) and MCP are not part of it.
        options.ShouldInclude = description => description.RelativePath?.StartsWith("api/", StringComparison.OrdinalIgnoreCase) == true;
        options.AddDocumentTransformer((document, context, _) =>
        {
            var localizer = ApiDocsLocalizer.For(context.ApplicationServices);
            var culture = ApiDocsLocalizer.RequestedCulture(context.ApplicationServices);
            AddSchemes(document, text => localizer.Translate(text, culture));
            return Task.CompletedTask;
        });
        options.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;
            var anonymous = metadata.OfType<IAllowAnonymous>().Any();
            var policies = metadata.OfType<IAuthorizeData>().Select(a => a.Policy).Where(p => p is not null).ToHashSet(StringComparer.Ordinal);
            AddAccessExtensions(operation, metadata, anonymous, policies);
            if (anonymous) return Task.CompletedTask;
            if (policies.Count == 0 && !metadata.OfType<IAuthorizeData>().Any()) return Task.CompletedTask;
            var schemes = policies.Overlaps(SessionPolicies) ? SessionSchemes : ReadSchemes;
            operation.Security ??= [];
            foreach (var scheme in schemes)
                operation.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(scheme, context.Document)] = [] });
            return Task.CompletedTask;
        });
        return options;
    }

    /// <summary>
    /// Extension of every operation naming who may call it, derived from its authorization policies: <c>public</c> (anonymous),
    /// <c>read</c> (knowledge read access: browser session, API key or OAuth token), <c>session</c> (a signed-in browser session;
    /// project endpoints also check the permission on the project) or <c>administrator</c> (the administrator role, browser session).
    /// The API reference of the documentation site is generated from it (ApiReferencePagesTests).
    /// </summary>
    public const string AccessExtension = "x-contextindex-access";

    /// <summary>Extension naming the rate limiting policy of the operation (<c>api</c>, <c>plugin-admin</c>); absent when the operation is not rate limited.</summary>
    public const string RateLimitExtension = "x-contextindex-rate-limit";

    private static void AddAccessExtensions(OpenApiOperation operation, IList<object> metadata, bool anonymous, HashSet<string?> policies)
    {
        var access = anonymous ? "public"
            : policies.Contains(Policies.Administrator) ? "administrator"
            : policies.Overlaps(SessionPolicies) ? "session"
            : metadata.OfType<IAuthorizeData>().Any() ? "read"
            : "public";
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions[AccessExtension] = new JsonNodeExtension(JsonValue.Create(access));
        // The last rate limiting metadata wins (an endpoint can override its group); DisableRateLimiting turns it off.
        var rateLimit = metadata.LastOrDefault(m => m is EnableRateLimitingAttribute or DisableRateLimitingAttribute);
        if (rateLimit is EnableRateLimitingAttribute { PolicyName: { } policy })
            operation.Extensions[RateLimitExtension] = new JsonNodeExtension(JsonValue.Create(policy));
    }

    /// <summary>Adds the ContextIndex security schemes to the document components (descriptions through <paramref name="translate"/>, English without).</summary>
    public static void AddSchemes(OpenApiDocument document, Func<string, string>? translate = null)
    {
        translate ??= static text => text;
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = "X-Api-Key",
            Description = translate("Read-only API key (cix_...) in the X-Api-Key header. Same keys as the Bearer scheme; knowledge and graph explorer endpoints only."),
        };
        document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "cix_ API key",
            Description = translate("Read-only API key as 'Authorization: Bearer cix_...' (create one under API Access in the web UI; the secret is shown once). " +
                                    "Knowledge and graph explorer endpoints only; OAuth access tokens of MCP clients use the same header."),
        };
        document.Components.SecuritySchemes[CookieScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = "ContextIndex.Auth",
            Description = translate("Browser session from /account/login. Nothing to enter on /api/docs: the browser sends the HttpOnly session cookie with every " +
                                    "request of the page. Required by management and administration endpoints; state-changing requests must also send " +
                                    "X-Requested-With: ContextIndex."),
        };
    }
}
