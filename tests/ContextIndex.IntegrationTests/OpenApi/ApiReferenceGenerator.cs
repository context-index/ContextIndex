using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>
/// Renders the HTTP API reference of the documentation site (website/docs/http-api/reference) from the OpenAPI document: an index
/// page with the groups and every endpoint, and one page per tag with each endpoint (method and path, summary, access, authentication,
/// rate limit, parameters, request body, responses, a curl example) and the schemas its requests and responses use.
/// <para>
/// Only the part between <see cref="BeginMarker"/> and <see cref="EndMarker"/> is generated; the front matter and the prose before
/// and after the markers are written by hand and survive regeneration (<see cref="Merge"/>). The output is deterministic: the same
/// document always gives the same text, so <see cref="ApiReferencePagesTests"/> can compare it with the pages.
/// </para>
/// <para>
/// Links between pages are relative URLs without file extension, as everywhere on the site (website/README.md): a link to a file
/// breaks in a language in which the target page is translated and the linking page is not. The index page is the index document
/// of its folder (URL <c>/docs/http-api/reference</c>), so its relative links start in <c>http-api/</c> (<c>./reference/knowledge</c>).
/// </para>
/// </summary>
internal static partial class ApiReferenceGenerator
{
    public const string BeginMarker = "{/* BEGIN GENERATED API REFERENCE: written by ApiReferencePagesTests from the OpenAPI document. Do not edit by hand; edit the prose outside the markers. */}";
    public const string EndMarker = "{/* END GENERATED API REFERENCE */}";

    /// <summary>The address of a local installation, as in the other pages of the HTTP API section.</summary>
    public const string BaseUrl = "http://127.0.0.1:5184";

    private static readonly string[] Methods = ["get", "put", "post", "delete", "patch"];

    /// <summary>The order of the groups (as on the HTTP API page); tags not listed here follow in alphabetical order.</summary>
    private static readonly string[] TagOrder =
    [
        "System", "Knowledge", "Graph explorer", "Project management", "Indexing", "Project databases", "API keys", "Reports", "Chat", "Monitoring",
        "My notifications", "Administration", "Chat administration", "Monitoring administration", "Notification administration", "Database connectors",
        "Management database",
    ];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Compact = new() { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A page of the reference: its file name, the default head of a new page (front matter and intro) and the generated part.</summary>
    public sealed record Page(string FileName, string DocumentId, string DefaultHead, string Generated);

    private sealed record Operation(string Method, string Path, string Tag, JsonElement Element)
    {
        public string Key => $"{Method.ToUpperInvariant()} {Path}";
        public string Anchor => Slug(Method + " " + (Path.StartsWith("/api/v1/", StringComparison.Ordinal) ? Path["/api/v1/".Length..] : Path));
        public string Access => Element.TryGetProperty("x-contextindex-access", out var access) ? access.GetString() ?? "" : "";
    }

    public static IReadOnlyList<Page> Generate(JsonElement document)
    {
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var operations = new List<Operation>();
        foreach (var path in document.GetProperty("paths").EnumerateObject())
            foreach (var method in path.Value.EnumerateObject().Where(m => Methods.Contains(m.Name)))
            {
                var tag = method.Value.TryGetProperty("tags", out var tags) && tags.GetArrayLength() > 0 ? tags[0].GetString()! : "Other";
                operations.Add(new Operation(method.Name, path.Name, tag, method.Value));
            }
        var duplicate = operations.GroupBy(o => (o.Tag, o.Anchor)).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException("Two operations share the anchor " + duplicate.Key.Anchor);

        var groups = operations.GroupBy(o => o.Tag)
            .OrderBy(g => Array.IndexOf(TagOrder, g.Key) is var i and >= 0 ? i : int.MaxValue).ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        var pages = new List<Page> { IndexPage(groups) };
        foreach (var group in groups) pages.Add(TagPage(group.Key, [.. group], schemas));
        return pages;
    }

    public static string FileName(string tag) => Slug(tag) + ".mdx";

    // ------------------------------------------------------------------ index page

    private static Page IndexPage(List<IGrouping<string, Operation>> groups)
    {
        var text = new StringBuilder();
        text.Append("## Groups {#groups}\n\n");
        text.Append("| Group | Endpoints | Access |\n|---|---|---|\n");
        foreach (var group in groups)
        {
            var access = group.Select(o => o.Access).Distinct().OrderBy(AccessRank).Select(AccessLabel);
            text.Append(CultureInfo.InvariantCulture, $"| [{Cell(group.Key)}](./reference/{Slug(group.Key)}) | {group.Count()} | {string.Join(", ", access)} |\n");
        }
        text.Append(CultureInfo.InvariantCulture, $"\n{groups.Sum(g => g.Count())} endpoints in {groups.Count} groups.\n\n");
        text.Append("## All endpoints {#all-endpoints}\n\n");
        text.Append("| Endpoint | Summary | Group | Access |\n|---|---|---|---|\n");
        foreach (var group in groups)
            foreach (var operation in group)
                text.Append(CultureInfo.InvariantCulture,
                    $"| [`{operation.Key}`](./reference/{Slug(group.Key)}#{operation.Anchor}) | {Cell(Summary(operation))} | {Cell(group.Key)} | {AccessLabel(operation.Access)} |\n");
        const string head = """
            ---
            title: API reference
            description: Every endpoint of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples.
            ---

            The reference of every endpoint of the HTTP API under `/api/v1`.

            """;
        return new Page("index.mdx", "http-api/reference/index", head, text.ToString());
    }

    // ------------------------------------------------------------------ tag pages

    private static Page TagPage(string tag, List<Operation> operations, JsonElement schemas)
    {
        var text = new StringBuilder();
        text.Append("| Endpoint | Summary | Access |\n|---|---|---|\n");
        foreach (var operation in operations)
            text.Append(CultureInfo.InvariantCulture, $"| [`{operation.Key}`](#{operation.Anchor}) | {Cell(Summary(operation))} | {AccessLabel(operation.Access)} |\n");
        text.Append('\n');

        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var operation in operations)
        {
            RenderOperation(text, operation);
            foreach (var part in new[] { "parameters", "requestBody", "responses" })
                if (operation.Element.TryGetProperty(part, out var element)) CollectSchemas(element, schemas, used);
        }
        used.Remove("ProblemDetails");
        if (used.Count > 0)
        {
            text.Append("## Schemas {#schemas}\n\n");
            text.Append("The JSON objects of the requests and responses on this page. Property names are `camelCase`; properties whose value is `null` are left out of responses.\n\n");
            foreach (var name in used) RenderSchema(text, name, schemas.GetProperty(name));
        }
        var head = $"""
            ---
            title: {tag}
            description: The {tag} endpoints of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples.
            toc_max_heading_level: 2
            ---

            The endpoints of the group *{tag}*. How to read this page: [API reference](../reference).

            """;
        return new Page(FileName(tag), "http-api/reference/" + Slug(tag), head, text.ToString());
    }

    private static void RenderOperation(StringBuilder text, Operation operation)
    {
        var element = operation.Element;
        text.Append(CultureInfo.InvariantCulture, $"## `{operation.Key}` {{#{operation.Anchor}}}\n\n");
        text.Append(Prose(Summary(operation))).Append("\n\n");
        if (String(element, "description") is { Length: > 0 } description) text.Append(Prose(description)).Append("\n\n");

        var parameters = element.TryGetProperty("parameters", out var list) ? list.EnumerateArray().ToList() : [];
        var csrf = parameters.Any(p => String(p, "in") == "header" && String(p, "name") == "X-Requested-With");
        text.Append("| | |\n|---|---|\n");
        text.Append(CultureInfo.InvariantCulture, $"| Access | {AccessText(operation.Access)} |\n");
        text.Append(CultureInfo.InvariantCulture, $"| Authentication | {AuthenticationText(element)} |\n");
        if (csrf) text.Append("| CSRF header | `X-Requested-With: ContextIndex` with the browser session ([why](../authentication#the-csrf-header)) |\n");
        text.Append(CultureInfo.InvariantCulture, $"| Rate limit | {RateLimitText(element)} |\n\n");

        if (parameters.Count > 0)
        {
            text.Append("**Parameters**\n\n| Name | In | Type | Required | Default | Description |\n|---|---|---|---|---|---|\n");
            foreach (var parameter in parameters)
            {
                var schema = parameter.TryGetProperty("schema", out var s) ? s : default;
                var required = parameter.TryGetProperty("required", out var r) && r.GetBoolean();
                var defaultValue = schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("default", out var d) ? $"`{Raw(d)}`" : "";
                // The description repeats the default as a paragraph ("Default: `10`."); the Default column shows it already.
                var parameterDescription = string.Join("\n\n", (String(parameter, "description") ?? "").ReplaceLineEndings("\n").Split("\n\n")
                    .Where(p => defaultValue.Length == 0 || p.Trim() != $"Default: {defaultValue}."));
                text.Append(CultureInfo.InvariantCulture,
                    $"| `{String(parameter, "name")}` | {String(parameter, "in")} | {TypeText(schema)} | {(required ? "yes" : "no")} | {Cell(defaultValue)} | {Cell(parameterDescription)} |\n");
            }
            text.Append('\n');
        }

        if (element.TryGetProperty("requestBody", out var body) && body.TryGetProperty("content", out var bodyContent))
        {
            var required = body.TryGetProperty("required", out var r) && r.GetBoolean();
            text.Append(CultureInfo.InvariantCulture, $"**Request body** ({(required ? "required" : "optional")})\n\n");
            text.Append("| Content type | Schema |\n|---|---|\n");
            foreach (var media in bodyContent.EnumerateObject())
                text.Append(CultureInfo.InvariantCulture, $"| `{media.Name}` | {(media.Value.TryGetProperty("schema", out var schema) ? TypeText(schema) : "")} |\n");
            text.Append('\n');
            if (FirstBodyExample(bodyContent) is { } example)
            {
                text.Append(CultureInfo.InvariantCulture, $"Example{(example.Summary is { Length: > 0 } summary ? $" ({Prose(summary)})" : "")}:\n\n");
                text.Append("```json\n").Append(JsonSerializer.Serialize(example.Value, Indented).ReplaceLineEndings("\n")).Append("\n```\n\n");
            }
        }

        text.Append("**Responses**\n\n| Status | Meaning | Body |\n|---|---|---|\n");
        foreach (var response in element.GetProperty("responses").EnumerateObject())
        {
            var bodies = response.Value.TryGetProperty("content", out var content)
                ? content.EnumerateObject().Select(m => m.Name == "application/problem+json"
                    ? "`application/problem+json`: [problem details](../errors#the-format)"
                    : $"`{m.Name}`" + (m.Value.TryGetProperty("schema", out var schema) ? ": " + TypeText(schema) : "")).ToList()
                : [];
            text.Append(CultureInfo.InvariantCulture,
                $"| `{response.Name}` | {Cell(String(response.Value, "description") ?? "")} | {(bodies.Count == 0 ? "No body" : string.Join("<br/>", bodies))} |\n");
        }
        text.Append('\n');

        text.Append("**Example**\n\n```bash\n").Append(Curl(operation, parameters)).Append("\n```\n\n");
    }

    private static string Summary(Operation operation) => String(operation.Element, "summary") ?? "";

    // ------------------------------------------------------------------ access, authentication, rate limits

    private static int AccessRank(string access) => access switch { "public" => 0, "read" => 1, "session" => 2, "administrator" => 3, _ => 4 };

    private static string AccessLabel(string access) => access switch
    {
        "public" => "Public",
        "read" => "Read",
        "session" => "Session",
        "administrator" => "Administrator",
        _ => throw new InvalidOperationException($"Unknown access '{access}': describe it in ApiReferenceGenerator."),
    };

    private static string AccessText(string access) => access switch
    {
        "public" => "Public: no credentials needed.",
        "read" => "Read: any authenticated caller. Only projects the caller may read are visible; another project answers `404`.",
        "session" => "Session: a signed-in user. Endpoints of a project also check the permission on that project ([who may call what](../authentication#who-may-call-what)).",
        "administrator" => "Administrator: the administrator role.",
        _ => throw new InvalidOperationException($"Unknown access '{access}': describe it in ApiReferenceGenerator."),
    };

    private static string AuthenticationText(JsonElement operation)
    {
        var schemes = operation.TryGetProperty("security", out var security)
            ? security.EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).Distinct().ToList()
            : [];
        if (schemes.Count == 0) return "None";
        var texts = schemes.Select(s => s switch
        {
            "ApiKey" => "API key in `X-Api-Key`",
            "Bearer" => "`Authorization: Bearer` with an API key (`cix_…`) or an OAuth access token (scope `contextindex.read`)",
            "Cookie" => "browser session (cookie `ContextIndex.Auth`)",
            _ => throw new InvalidOperationException($"Unknown security scheme '{s}': describe it in ApiReferenceGenerator."),
        }).ToList();
        var result = string.Join("; ", texts);
        result = char.ToUpperInvariant(result[0]) + result[1..];
        return schemes is ["Cookie"] ? result + " only: API keys and OAuth tokens get `403`" : result;
    }

    private static string RateLimitText(JsonElement operation) =>
        !operation.TryGetProperty("x-contextindex-rate-limit", out var policy) ? "None"
        : policy.GetString() switch
        {
            "api" => "[API](../versioning#rate-limits): per API key, else per user, else per client address",
            "plugin-admin" => "[Plugin administration](../versioning#rate-limits): per API key, else per user, else per client address",
            var other => $"Policy `{other}` ([rate limits](../versioning#rate-limits))",
        };

    // ------------------------------------------------------------------ curl

    private static string Curl(Operation operation, List<JsonElement> parameters)
    {
        var element = operation.Element;
        var options = new List<string>();
        if (operation.Method != "get") options.Add("-X " + operation.Method.ToUpperInvariant());
        var schemes = element.TryGetProperty("security", out var security)
            ? security.EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).ToHashSet(StringComparer.Ordinal)
            : [];
        if (schemes.Contains("ApiKey")) options.Add("-H \"X-Api-Key: $CONTEXTINDEX_KEY\"");
        else if (schemes.Contains("Cookie")) options.Add("-b \"$CONTEXTINDEX_COOKIE\"");
        foreach (var header in parameters.Where(p => String(p, "in") == "header" && p.TryGetProperty("required", out var r) && r.GetBoolean()))
            options.Add($"-H \"{String(header, "name")}: {ExampleText(header)}\"");

        if (element.TryGetProperty("requestBody", out var body) && body.TryGetProperty("content", out var content))
        {
            if (FirstBodyExample(content) is { } example)
            {
                options.Add("-H \"Content-Type: application/json\"");
                options.Add("-d '" + JsonSerializer.Serialize(example.Value, Compact).Replace("'", "'\\''", StringComparison.Ordinal) + "'");
            }
            else if (content.EnumerateObject().FirstOrDefault() is { Name: { Length: > 0 } type })
            {
                options.Add($"-H \"Content-Type: {type}\"");
                options.Add("--data-binary \"@" + UploadFileName(type) + "\"");
            }
        }

        var responses = element.GetProperty("responses").EnumerateObject().Where(r => r.Name.StartsWith('2'))
            .SelectMany(r => r.Value.TryGetProperty("content", out var c) ? c.EnumerateObject().Select(m => m.Name) : []).ToList();
        if (responses.Contains("text/event-stream")) options.Add("-N");
        if (responses.FirstOrDefault(t => t is "application/pdf" or "application/zip") is { } download)
        {
            var segment = operation.Path[(operation.Path.LastIndexOf('/') + 1)..];
            options.Add("-o " + (segment.Contains('.', StringComparison.Ordinal) ? segment : segment + (download == "application/pdf" ? ".pdf" : ".zip")));
        }

        var path = operation.Path;
        foreach (var parameter in parameters.Where(p => String(p, "in") == "path"))
            path = path.Replace("{" + String(parameter, "name") + "}", Uri.EscapeDataString(ExampleText(parameter)), StringComparison.Ordinal);
        var query = parameters.Where(p => String(p, "in") == "query" && p.TryGetProperty("required", out var r) && r.GetBoolean())
            .Select(p => String(p, "name") + "=" + Uri.EscapeDataString(ExampleText(p))).ToList();
        var url = BaseUrl + path + (query.Count > 0 ? "?" + string.Join('&', query) : "");
        options.Add($"\"{url}\"");
        return "curl " + string.Join(" \\\n  ", options);
    }

    private static string UploadFileName(string contentType) => contentType switch
    {
        "application/vnd.contextindex.plugin-package" => "plugin.cipkg",
        "application/zip" => "package.zip",
        _ => "file.bin",
    };

    /// <summary>The example of a parameter as text: <c>example</c>, else the first of <c>examples</c>, else the default, else a placeholder.</summary>
    private static string ExampleText(JsonElement parameter)
    {
        JsonElement? value = parameter.TryGetProperty("example", out var example) ? example
            : parameter.TryGetProperty("examples", out var examples) && examples.EnumerateObject().FirstOrDefault() is { Value: var first } && first.ValueKind == JsonValueKind.Object
              && first.TryGetProperty("value", out var v) ? v
            : parameter.TryGetProperty("schema", out var schema) && schema.TryGetProperty("default", out var d) ? d
            : null;
        if (value is not { } found) return "<" + String(parameter, "name") + ">";
        if (found.ValueKind == JsonValueKind.Array) found = found.EnumerateArray().FirstOrDefault();
        return found.ValueKind == JsonValueKind.String ? found.GetString()! : found.GetRawText();
    }

    private static (string? Summary, JsonElement Value)? FirstBodyExample(JsonElement content)
    {
        foreach (var media in content.EnumerateObject().Where(m => m.Name.Contains("json", StringComparison.Ordinal)))
        {
            if (media.Value.TryGetProperty("examples", out var examples) && examples.EnumerateObject().FirstOrDefault() is { Value: { ValueKind: JsonValueKind.Object } first }
                && first.TryGetProperty("value", out var value))
                return (String(first, "summary"), value);
            if (media.Value.TryGetProperty("example", out var single)) return (null, single);
        }
        return null;
    }

    // ------------------------------------------------------------------ schemas

    private static void CollectSchemas(JsonElement element, JsonElement schemas, SortedSet<string> used)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name == "$ref" && SchemaName(property.Value.GetString()) is { } name)
                    {
                        if (used.Add(name) && schemas.TryGetProperty(name, out var schema)) CollectSchemas(schema, schemas, used);
                    }
                    else if (property.Name != "examples" && property.Name != "example") CollectSchemas(property.Value, schemas, used);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray()) CollectSchemas(item, schemas, used);
                break;
        }
    }

    private static string? SchemaName(string? reference) =>
        reference is not null && reference.StartsWith("#/components/schemas/", StringComparison.Ordinal) ? reference["#/components/schemas/".Length..] : null;

    private static string SchemaAnchor(string name) => "schema-" + Slug(name);

    private static void RenderSchema(StringBuilder text, string name, JsonElement schema)
    {
        text.Append(CultureInfo.InvariantCulture, $"### `{name}` {{#{SchemaAnchor(name)}}}\n\n");
        if (String(schema, "description") is { Length: > 0 } description) text.Append(Prose(description)).Append("\n\n");
        if (schema.TryGetProperty("properties", out var properties) && properties.EnumerateObject().Any())
        {
            var required = schema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(e => e.GetString()).ToHashSet(StringComparer.Ordinal) : [];
            text.Append("| Property | Type | Required | Description |\n|---|---|---|---|\n");
            foreach (var property in properties.EnumerateObject())
                text.Append(CultureInfo.InvariantCulture,
                    $"| `{property.Name}` | {TypeText(property.Value)} | {(required.Contains(property.Name) ? "yes" : "no")} | {Cell(PropertyDescription(property.Value))} |\n");
            text.Append('\n');
        }
        else
        {
            text.Append(CultureInfo.InvariantCulture, $"Type: {TypeText(schema, link: false)}.\n\n");
        }
    }

    private static string PropertyDescription(JsonElement schema)
    {
        var parts = new List<string>();
        if (String(schema, "description") is { Length: > 0 } description) parts.Add(description);
        if (schema.TryGetProperty("default", out var d)) parts.Add($"Default: `{Raw(d)}`.");
        if (schema.TryGetProperty("minLength", out var minLength)) parts.Add($"At least {minLength.GetRawText()} characters.");
        if (schema.TryGetProperty("maxLength", out var maxLength)) parts.Add($"At most {maxLength.GetRawText()} characters.");
        if (schema.TryGetProperty("minimum", out var minimum)) parts.Add($"Minimum: {Raw(minimum)}.");
        if (schema.TryGetProperty("maximum", out var maximum)) parts.Add($"Maximum: {Raw(maximum)}.");
        if (String(schema, "pattern") is { } pattern && !IsNumberPattern(pattern)) parts.Add($"Pattern: `{pattern}`.");
        return string.Join(" ", parts);
    }

    /// <summary>
    /// The type of a schema in words, with links to the schemas of the page: <c>integer (int32)</c>, <c>string, nullable</c>,
    /// <c>array of SearchResultItem</c>, <c>map of string to …</c>, <c>one of `a`, `b`</c>. Numbers that the server also reads
    /// from strings (<c>["integer", "string"]</c> with a number pattern) are shown as numbers.
    /// </summary>
    private static string TypeText(JsonElement schema, bool link = true)
    {
        if (schema.ValueKind != JsonValueKind.Object) return "any";
        if (String(schema, "$ref") is { } reference)
        {
            var name = SchemaName(reference) ?? reference;
            if (name == "ProblemDetails") return "[problem details](../errors#the-format)";
            return link ? $"[`{name}`](#{SchemaAnchor(name)})" : $"`{name}`";
        }
        foreach (var combinator in new[] { "oneOf", "anyOf" })
        {
            if (!schema.TryGetProperty(combinator, out var variants)) continue;
            var nullable = variants.EnumerateArray().Any(v => String(v, "type") == "null");
            var others = variants.EnumerateArray().Where(v => String(v, "type") != "null").Select(v => TypeText(v, link)).ToList();
            return string.Join(" or ", others) + (nullable ? ", nullable" : "");
        }
        if (schema.TryGetProperty("allOf", out var all)) return string.Join(" and ", all.EnumerateArray().Select(v => TypeText(v, link)));

        var types = schema.TryGetProperty("type", out var type)
            ? type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToList() : [type.GetString()!]
            : [];
        var isNullable = types.Remove("null");
        if (types.Contains("string") && (types.Contains("integer") || types.Contains("number")) && String(schema, "pattern") is { } pattern && IsNumberPattern(pattern))
            types.Remove("string");
        string text;
        if (schema.TryGetProperty("enum", out var values))
        {
            var listed = values.EnumerateArray().Where(v => v.ValueKind != JsonValueKind.Null).Select(v => $"`{Raw(v)}`");
            text = (types.Count > 0 ? string.Join(" or ", types) + ", " : "") + "one of " + string.Join(", ", listed);
            isNullable |= values.EnumerateArray().Any(v => v.ValueKind == JsonValueKind.Null);
        }
        else if (types.Count == 0)
        {
            text = "any";
        }
        else
        {
            text = string.Join(" or ", types.Select(t => t switch
            {
                "array" => "array of " + (schema.TryGetProperty("items", out var items) ? TypeText(items, link) : "any"),
                "object" when schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.Object =>
                    "map of string to " + TypeText(additional, link),
                _ => t + (String(schema, "format") is { } format ? $" ({format})" : ""),
            }));
        }
        return text + (isNullable ? ", nullable" : "");
    }

    [GeneratedRegex(@"^\^-\?\(\?:0\|\[1-9\]")]
    private static partial Regex NumberPattern();

    private static bool IsNumberPattern(string pattern) => NumberPattern().IsMatch(pattern);

    // ------------------------------------------------------------------ text

    private static string? String(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Raw(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    /// <summary>
    /// Text from the document as MDX prose: outside code spans, <c>{</c>, <c>}</c> and <c>&lt;</c> would start JSX expressions or
    /// tags, so they are escaped.
    /// </summary>
    public static string Prose(string text)
    {
        text = text.ReplaceLineEndings("\n").Trim();
        var result = new StringBuilder(text.Length + 16);
        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '`')
            {
                var run = 0;
                while (i + run < text.Length && text[i + run] == '`') run++;
                var fence = new string('`', run);
                var close = text.IndexOf(fence, i + run, StringComparison.Ordinal);
                if (close > 0)
                {
                    result.Append(text, i, close + run - i);
                    i = close + run;
                    continue;
                }
                result.Append(fence);
                i += run;
                continue;
            }
            result.Append(text[i] switch { '{' => "\\{", '}' => "\\}", '<' => "&lt;", _ => text[i].ToString() });
            i++;
        }
        return result.ToString();
    }

    /// <summary>Text for a table cell: MDX-escaped, pipes escaped, line breaks as <c>&lt;br/&gt;</c>.</summary>
    public static string Cell(string text) =>
        Prose(text).Replace("|", "\\|", StringComparison.Ordinal).Replace("\n\n", "\n", StringComparison.Ordinal).Replace("\n", "<br/>", StringComparison.Ordinal);

    public static string Slug(string text) => SlugSeparator().Replace(text.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugSeparator();

    // ------------------------------------------------------------------ pages on disk

    /// <summary>
    /// The page text with <paramref name="page"/>'s generated part: the part between the markers of <paramref name="existing"/> is
    /// replaced and everything else is kept; a page without markers gets them appended; a new page starts with the default head.
    /// </summary>
    public static string Merge(string? existing, Page page)
    {
        var generated = BeginMarker + "\n\n" + page.Generated.TrimEnd('\n') + "\n\n" + EndMarker;
        if (existing is null) return page.DefaultHead.ReplaceLineEndings("\n").TrimEnd('\n') + "\n\n" + generated + "\n";
        existing = existing.ReplaceLineEndings("\n");
        var begin = existing.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = existing.IndexOf(EndMarker, StringComparison.Ordinal);
        if (begin < 0 || end < begin) return existing.TrimEnd('\n') + "\n\n" + generated + "\n";
        return existing[..begin] + generated + existing[(end + EndMarker.Length)..];
    }

    /// <summary>The generated part of a page (between the markers), or null without markers.</summary>
    public static string? GeneratedPart(string page)
    {
        page = page.ReplaceLineEndings("\n");
        var begin = page.IndexOf(BeginMarker, StringComparison.Ordinal);
        var end = page.IndexOf(EndMarker, StringComparison.Ordinal);
        return begin < 0 || end < begin ? null : page[(begin + BeginMarker.Length)..end].Trim('\n') + "\n";
    }
}
