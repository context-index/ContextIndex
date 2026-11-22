using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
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
            if (metadata.OfType<IAllowAnonymous>().Any()) return Task.CompletedTask;
            var policies = metadata.OfType<IAuthorizeData>().Select(a => a.Policy).Where(p => p is not null).ToHashSet(StringComparer.Ordinal);
            if (policies.Count == 0 && !metadata.OfType<IAuthorizeData>().Any()) return Task.CompletedTask;
            var schemes = policies.Overlaps(SessionPolicies) ? SessionSchemes : ReadSchemes;
            operation.Security ??= [];
            foreach (var scheme in schemes)
                operation.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(scheme, context.Document)] = [] });
            return Task.CompletedTask;
        });
        return options;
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
