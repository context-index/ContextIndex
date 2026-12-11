// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Api;
using ContextIndex.Api.Documentation;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace ContextIndex.Web;

/// <summary>
/// Makes the OpenAPI document (and with it the API reference at <c>/api/docs</c>) self-explanatory, with transformers instead
/// of per-endpoint boilerplate: every parameter gets its description, default, allowed values with their meaning, limits and
/// realistic examples from <see cref="ApiParameterCatalog"/>; every JSON request body gets named examples from
/// <see cref="ApiRequestExamples"/> (Scalar's example selector fills the body); state-changing session endpoints document the
/// CSRF header as a prefilled header parameter; problem responses reference shared examples; the document description explains
/// authentication, public endpoints, 401 vs 403 and the error format. All of this text is shown in the UI language of the
/// API reference (<c>?lang=</c>, see <see cref="ApiDocsLocalizer"/>); the plain document stays English.
/// </summary>
public static class OpenApiDocumentation
{
    public const string CsrfHeaderDescription =
        "CSRF protection of the browser session: state-changing requests must send exactly this header and value (prefilled here).";

    private static readonly (string Status, string Name, string Summary, string Json)[] ProblemExamples =
    [
        ("400", "ValidationProblem", "A parameter or body field is invalid",
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Invalid request","status":400,"detail":"q: The search text is required.","errors":{"q":["The search text is required."]},"traceId":"00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"}"""),
        ("401", "Unauthorized", "Not signed in, or the API key is unknown, revoked or expired",
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.2","title":"Unauthorized","status":401,"detail":"Authentication is required: sign in to the web UI (browser session) or send an API key as 'Authorization: Bearer cix_...'.","traceId":"00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"}"""),
        ("403", "Forbidden", "Authenticated, but the role, project permission, session or CSRF header is missing",
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.4","title":"Forbidden","status":403,"detail":"Administrator permission is required.","traceId":"00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"}"""),
        ("404", "NotFound", "Unknown, or a project you cannot read",
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not found","status":404,"detail":"Project 'shop-backend' was not found.","traceId":"00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"}"""),
        ("429", "TooManyRequests", "Rate limit reached (see Retry-After)",
            """{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,"detail":"Too many requests. Wait before retrying.","traceId":"00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"}"""),
    ];

    static OpenApiDocumentation()
    {
        ApiRequestExamples.Register(typeof(Security.OAuth.OAuthClientRequest),
        [
            new("vscode", "An MCP client with a loopback redirect", new Security.OAuth.OAuthClientRequest("vscode-mcp", "VS Code MCP", ["http://127.0.0.1:33418/callback"])),
        ]);
        var grafanaCloud = new Modules.Monitoring.Observability.ObservabilitySettings
        {
            Endpoint = "https://otlp-gateway-prod-eu-west-2.grafana.net/otlp", Protocol = Modules.Monitoring.Observability.OtlpProtocols.HttpProtobuf, ExportIntervalSeconds = 10,
            LogsEnabled = true, LogMinimumLevel = "Warning",
        };
        var collector = new Modules.Monitoring.Observability.ObservabilitySettings { Endpoint = "http://otel-collector:4317", Protocol = Modules.Monitoring.Observability.OtlpProtocols.Grpc };
        ApiRequestExamples.Register(typeof(Observability.ObservabilitySaveRequest),
        [
            new("grafana-cloud", "Grafana Cloud with an access token", new Observability.ObservabilitySaveRequest(grafanaCloud, "Authorization=Basic MTIzNDU2OmdsY19leGFtcGxl")),
            new("collector", "A local OpenTelemetry Collector, headers kept", new Observability.ObservabilitySaveRequest(collector, null)),
            new("off", "Export off (defaults otherwise)", new Observability.ObservabilitySaveRequest(new Modules.Monitoring.Observability.ObservabilitySettings { ExportEnabled = false }, null)),
        ]);
        ApiRequestExamples.Register(typeof(Observability.ObservabilityViewTestRequest),
        [
            new("collector", "Test a local collector", new Observability.ObservabilityViewTestRequest(collector, null)),
        ]);
        ApiRequestExamples.Register(typeof(Infrastructure.Logging.LogMailRequest),
        [
            new("errors", "Today's errors", new Infrastructure.Logging.LogMailRequest
            {
                To = "ops@example.org", Query = new Infrastructure.Logging.LogQuery { MinLevel = "Error", From = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero) },
            }),
            new("files", "Whole files of a week", new Infrastructure.Logging.LogMailRequest
            {
                To = "ops@example.org", FilesStream = "app", FilesFrom = new DateOnly(2026, 11, 16), FilesTo = new DateOnly(2026, 11, 22),
            }),
        ]);
        ApiRequestExamples.Register(typeof(Observability.LogDeleteRequest),
        [
            new("older", "Application log files before a day", new Observability.LogDeleteRequest("app", new DateOnly(2026, 1, 1), "DELETE")),
            new("security-all", "The whole security log", new Observability.LogDeleteRequest("security", null, "DELETE")),
        ]);
    }

    public static OpenApiOptions AddContextIndexDocumentation(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, context, _) =>
        {
            var localizer = ApiDocsLocalizer.For(context.ApplicationServices);
            var culture = ApiDocsLocalizer.RequestedCulture(context.ApplicationServices);
            document.Info.Title = "ContextIndex API";
            document.Info.Version = "v1";
            document.Info.Description = localizer.Translate(Introduction, culture);
            document.Components ??= new OpenApiComponents();
            document.Components.Examples ??= new Dictionary<string, IOpenApiExample>();
            foreach (var (_, name, summary, json) in ProblemExamples)
                document.Components.Examples[name] = new OpenApiExample { Summary = localizer.Translate(summary, culture), Value = JsonNode.Parse(json) };
            localizer.TranslateDocument(document, culture);
            return Task.CompletedTask;
        });
        options.AddOperationTransformer((operation, context, _) =>
        {
            var json = context.ApplicationServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
            var localizer = ApiDocsLocalizer.For(context.ApplicationServices);
            var culture = ApiDocsLocalizer.RequestedCulture(context.ApplicationServices);
            string T(string english) => localizer.Translate(english, culture);
            var route = ApiParameterCatalog.NormalizeRoute(context.Description.RelativePath ?? "");
            foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
            {
                var location = parameter.In == ParameterLocation.Path ? "path" : "query";
                if (parameter.Name is { } name && ApiParameterCatalog.Find(route, name, location) is { } doc) Apply(parameter, doc, json, T);
                else if (parameter.Description is { } description) parameter.Description = T(description);
            }
            if (operation.RequestBody is OpenApiRequestBody { Content: { } content }
                && context.Description.ParameterDescriptions.FirstOrDefault(p => p.Source == BindingSource.Body)?.Type is { } bodyType
                && ApiRequestExamples.For(bodyType) is { Count: > 0 } examples)
            {
                foreach (var (mediaType, media) in content)
                {
                    if (!mediaType.Contains("json", StringComparison.OrdinalIgnoreCase) || media is not OpenApiMediaType concrete) continue;
                    concrete.Examples = examples.ToDictionary(e => e.Name, e => (IOpenApiExample)new OpenApiExample
                    {
                        Summary = T(e.Summary), Value = JsonSerializer.SerializeToNode(e.Value, e.Value.GetType(), json),
                    }, StringComparer.Ordinal);
                }
            }
            var method = context.Description.HttpMethod ?? "GET";
            if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method)
                && context.Description.ActionDescriptor.EndpointMetadata.OfType<CsrfHeaderFilter.Metadata>().Any())
            {
                operation.Parameters ??= [];
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = CsrfHeaderFilter.HeaderName, In = ParameterLocation.Header, Required = true, Description = T(CsrfHeaderDescription),
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create(CsrfHeaderFilter.HeaderValue)], Default = JsonValue.Create(CsrfHeaderFilter.HeaderValue) },
                    Example = JsonValue.Create(CsrfHeaderFilter.HeaderValue),
                });
            }
            foreach (var (status, name, _, _) in ProblemExamples)
            {
                if (operation.Responses?.TryGetValue(status, out var response) != true || response is not OpenApiResponse { Content: { } responseContent }) continue;
                if (responseContent.TryGetValue("application/problem+json", out var problem) && problem is OpenApiMediaType problemMedia)
                    problemMedia.Examples = new Dictionary<string, IOpenApiExample> { [name] = new OpenApiExampleReference(name, context.Document) };
            }
            return Task.CompletedTask;
        });
        return options;
    }

    private static void Apply(OpenApiParameter parameter, ApiParameterDoc doc, JsonSerializerOptions json, Func<string, string> T)
    {
        var text = new StringBuilder(T(doc.Description));
        if (doc.Values.Count > 0)
        {
            text.Append("\n\n").Append(doc.Closed ? T("Allowed values:") : T("Common values:"));
            foreach (var value in doc.Values) text.Append("\n- `").Append(value.Value).Append("`: ").Append(T(value.Meaning));
        }
        if (doc.Default is not null) text.Append("\n\n").Append(string.Format(CultureInfo.InvariantCulture, T("Default: `{0}`."), doc.Default));
        if (doc.Minimum is not null || doc.Maximum is not null)
            text.Append("\n\n").Append(string.Format(CultureInfo.InvariantCulture, T("Range: {0} to {1}."),
                doc.Minimum?.ToString(CultureInfo.InvariantCulture) ?? T("any"), doc.Maximum?.ToString(CultureInfo.InvariantCulture) ?? T("the server limit")));
        parameter.Description = text.ToString();
        if (parameter.Schema is OpenApiSchema schema)
        {
            if (doc.Default is not null) schema.Default = Typed(schema, doc.Default);
            if (doc.Closed && doc.Values.Count > 0 && (schema.Type & JsonSchemaType.Array) == 0)
                schema.Enum = doc.Values.Select(v => (JsonNode)JsonValue.Create(v.Value)).ToList();
            if (doc.Minimum is { } minimum) schema.Minimum = minimum.ToString(CultureInfo.InvariantCulture);
            if (doc.Maximum is { } maximum) schema.Maximum = maximum.ToString(CultureInfo.InvariantCulture);
            if (doc.MaxLength is { } maxLength) schema.MaxLength = maxLength;
        }
        if (doc.Examples.Count == 1)
        {
            parameter.Example = JsonSerializer.SerializeToNode(doc.Examples[0].Value, json);
            parameter.Examples = null;
        }
        else if (doc.Examples.Count > 1)
        {
            parameter.Example = null;
            parameter.Examples = doc.Examples.ToDictionary(e => e.Name, e => (IOpenApiExample)new OpenApiExample
            {
                Summary = T(e.Summary), Value = JsonSerializer.SerializeToNode(e.Value, json),
            }, StringComparer.Ordinal);
        }
    }

    private static JsonNode Typed(OpenApiSchema schema, string value)
    {
        var type = schema.Type ?? 0;
        if ((type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0 && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            return JsonValue.Create(number);
        if ((type & JsonSchemaType.Boolean) != 0 && bool.TryParse(value, out var flag)) return JsonValue.Create(flag);
        return JsonValue.Create(value);
    }

    /// <summary>The description of the document (Markdown; the introduction of the API reference).</summary>
    public const string Introduction = """
        Read-only knowledge retrieval (search, documents, hierarchy, entities, graph traces, impact analysis, tables, graph explorer) for
        tools and AI assistants, and — with a browser session or an API key with the write or admin scope — project management and administration. JSON in camelCase, enums as
        strings, nulls omitted.

        ## Authentication

        | Method | How to send it | What it can do |
        |---|---|---|
        | Browser session | Nothing to enter: when you are signed in to ContextIndex in this browser, every request sent from this page carries your session cookie (`ContextIndex.Auth`, HttpOnly) automatically. | Everything your roles and project permissions allow. The only way to change your password, recovery codes and sign-in methods. State-changing requests (POST, PUT, PATCH, DELETE) must also send `X-Requested-With: ContextIndex` — the header is prefilled on those operations. |
        | API key | `Authorization: Bearer cix_...` — choose **Bearer** in the authentication panel of this page and paste the key. `X-Api-Key: cix_...` works as well. | **Read-only** by default: knowledge and graph explorer endpoints of the projects the key may read (the owner's projects, optionally restricted per key). The `write` scope adds project management, chat and monitoring, the `admin` scope administration; never more than the owner may do. |
        | OAuth access token | `Authorization: Bearer <access token>` issued by the embedded authorization server (remote MCP clients). | Read-only, like an API key without the write or admin scope. |

        **Creating an API key:** in the web UI open **API Access** (`/account/api-keys`) → *Create API key*, choose a name, optional
        projects and an expiry, and copy the secret — it is shown once and stored only as a hash. With a browser session the same works with
        `POST /api/v1/account/api-keys`. Keys can be revoked at any time (`DELETE /api/v1/account/api-keys/{id}`).

        **Public endpoints:** only `GET /api/v1/health`. Every other endpoint needs one of the credentials above; this page itself and
        `/openapi/v1.json` are only served to signed-in users (the JSON document also to API keys).

        ## 401 or 403?

        - **401 Unauthorized** — no valid credentials: not signed in, the session expired, or the API key is unknown, revoked or
          expired. Sign in again or send a valid key.
        - **403 Forbidden** — the credentials are valid but not sufficient: the endpoint needs a browser session or an API key with the write or admin
          scope (OAuth tokens are read-only), another role (administrator, project manager), permission on the project, or the
          `X-Requested-With: ContextIndex` header is missing.
        - **404 Not found** — also for projects you cannot read: their existence is not revealed.

        ## Errors

        Every error is an RFC 7807 problem (`application/problem+json`) with `title`, `status`, `detail` and a `traceId` to quote
        to an administrator. Invalid parameters and bodies are a **400** whose `errors` object names each field, for example
        `{"detail": "q: The search text is required.", "errors": {"q": ["The search text is required."]}}`; malformed JSON points at the
        line and position. A **409** reports conflicting state (with `candidates` for ambiguous names), a **429** the rate limit
        (`Retry-After`). Responses never contain stack traces, request headers or cookies; unexpected errors are logged on the
        server and answered with a generic **500**.
        """;
}
