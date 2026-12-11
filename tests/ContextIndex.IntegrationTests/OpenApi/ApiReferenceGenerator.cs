// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Web;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>
/// Renders the HTTP API reference of the documentation site (docs-site/docs/http-api/reference and its translations under
/// docs-site/i18n/&lt;code&gt;/docusaurus-plugin-content-docs/current/http-api/reference) from the OpenAPI document: an index page with
/// the groups and every endpoint, and one page per tag with each endpoint (method and path, summary, access, authentication, rate
/// limit, parameters, request body, responses, a curl example) and the schemas its requests and responses use.
/// <para>
/// Only the part between <see cref="BeginMarker"/> and <see cref="EndMarker"/> is generated; the front matter and the prose before
/// and after the markers are written by hand and survive regeneration (<see cref="Merge"/>). The output is deterministic: the same
/// document always gives the same text, so <see cref="ApiReferencePagesTests"/> can compare it with the pages.
/// </para>
/// <para>
/// Languages: a translated page is rendered from the translated document of the application (<c>/openapi/v1.json?lang=&lt;code&gt;</c>,
/// the texts of <c>ApiDocs.&lt;code&gt;.resx</c>), so it says exactly what the interactive reference at <c>/api/docs</c> says. The
/// fixed texts of the pages (headings, table headers, access, authentication, rate limits, type names) are <see cref="FixedTexts"/>,
/// translated in the same resource files. Anchors, links, code, schema names and examples are the same in every language.
/// </para>
/// <para>
/// Links between pages are relative URLs without file extension, as everywhere on the site (docs-site/README.md): a link to a file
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
        "My notifications", "Account", "Administration", "Users and access", "Sign-in methods", "Chat administration", "Monitoring administration", "Notification administration", "Database connectors",
        "Management database",
    ];

    /// <summary>
    /// The English texts of the pages that do not come from the OpenAPI document. Each is translated in <c>ApiDocs.&lt;code&gt;.resx</c>
    /// under the key <see cref="ApiDocsLocalizer.KeyOf"/> of the English text (and listed in <c>ApiDocs.resx</c>). Texts with
    /// <c>{0}</c> are composite formats; <c>"{0}, {1}"</c>, <c>"{0}; {1}"</c> and <c>"{0}: {1}"</c> are the separators of the language.
    /// </summary>
    public static IReadOnlyList<string> FixedTexts { get; } =
    [
        // Index page.
        "Groups", "Group", "Endpoints", "Access", "{0} endpoints in {1} groups.", "All endpoints", "Endpoint", "Summary",
        "Public", "Read", "Session", "Administrator",
        // Default heads of new pages.
        "API reference",
        "Every endpoint of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples.",
        "The reference of every endpoint of the HTTP API under `/api/v1`.",
        "The {0} endpoints of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples.",
        "The endpoints of the group *{0}*. How to read this page: [API reference](../reference).",
        // Endpoints.
        "Authentication", "CSRF header", "`X-Requested-With: ContextIndex` with the browser session ([why](../authentication#the-csrf-header))",
        "Rate limit", "Parameters", "Name", "In", "Type", "Required", "Default", "Description", "path", "query", "header", "cookie", "yes", "no",
        "Request body", "required", "optional", "Content type", "Schema", "Example:", "Example ({0}):", "Responses", "Status", "Meaning", "Body",
        "No body", "Example", "[problem details](../errors#the-format)",
        "Public: no credentials needed.",
        "Read: any authenticated caller. Only projects the caller may read are visible; another project answers `404`.",
        "Session: a signed-in user, or an API key with the `write` scope. Endpoints of a project also check the permission on that project ([who may call what](../authentication#who-may-call-what)).",
        "Administrator: the administrator role (browser session, or an API key of an administrator with the `admin` scope).",
        "API keys need the scope `{0}`; OAuth access tokens get `403`",
        "None", "API key in `X-Api-Key`",
        "`Authorization: Bearer` with an API key (`cix_…`) or an OAuth access token (scope `contextindex.read`)",
        "browser session (cookie `ContextIndex.Auth`)", "{0} only: API keys and OAuth tokens get `403`",
        "No limit", "[API](../versioning#rate-limits): per API key, else per user, else per client address",
        "[Plugin administration](../versioning#rate-limits): per API key, else per user, else per client address",
        "Policy `{0}` ([rate limits](../versioning#rate-limits))",
        // Schemas.
        "Schemas",
        "The JSON objects of the requests and responses on this page. Property names are `camelCase`; properties whose value is `null` are left out of responses.",
        "Property", "Type: {0}.", "Default: `{0}`.", "At least {0} characters.", "At most {0} characters.", "Minimum: {0}.", "Maximum: {0}.", "Pattern: `{0}`.",
        // Types.
        "any", "string", "integer", "number", "boolean", "object", "array of {0}", "array of string", "array of integer", "array of number",
        "array of boolean", "array of object", "map of string to {0}", "one of {0}", "{0}, one of {1}", "{0}, nullable", "{0} or {1}", "{0} and {1}",
        // Separators.
        "{0}, {1}", "{0}; {1}", "{0}: {1}",
    ];

    private static readonly HashSet<string> FixedTextSet = new(FixedTexts, StringComparer.Ordinal);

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

    /// <summary>The fixed texts in one language (null: English), from <c>ApiDocs.&lt;code&gt;.resx</c> like the document's own texts.</summary>
    private sealed class Texts(CultureInfo? culture, IReadOnlyDictionary<string, string> tagNames)
    {
        public string this[string english] => FixedTextSet.Contains(english)
            ? ApiDocsLocalizer.Shared.Translate(english, culture)
            : throw new InvalidOperationException($"'{english}' is not one of ApiReferenceGenerator.FixedTexts: add it there and to ApiDocs.resx (English; the other languages get it in the pre-public translation pass).");

        public string Format(string english, params object[] arguments) => string.Format(CultureInfo.InvariantCulture, this[english], arguments);

        /// <summary>The items joined by a two-place format (<c>"{0} or {1}"</c>, <c>"{0}, {1}"</c>) of the language.</summary>
        public string Join(string format, IEnumerable<string> items) => items.Aggregate("", (a, b) => a.Length == 0 ? b : Format(format, a, b));

        /// <summary>The display name of a tag (the document's <c>x-displayName</c>; the name itself in English).</summary>
        public string Tag(string tag) => tagNames.TryGetValue(tag, out var name) ? name : tag;

        public string Capitalize(string text) =>
            text.Length == 0 ? text : char.ToUpper(text[0], culture ?? CultureInfo.InvariantCulture) + text[1..];
    }

    /// <summary>The pages in a language (<see cref="UiLanguages.DefaultCode"/>: English) from the document in that language.</summary>
    public static IReadOnlyList<Page> Generate(JsonElement document, string language = UiLanguages.DefaultCode)
    {
        var culture = language == UiLanguages.DefaultCode ? null : CultureInfo.GetCultureInfo(language);
        var tagNames = new Dictionary<string, string>(StringComparer.Ordinal);
        if (document.TryGetProperty("tags", out var declared))
            foreach (var tag in declared.EnumerateArray())
                if (String(tag, "name") is { } name && String(tag, "x-displayName") is { Length: > 0 } display) tagNames[name] = display;
        var t = new Texts(culture, tagNames);

        // Sales are closed: the sales properties of the schemas are not documented either (SalesClosedDocs).
        document = SalesClosedDocs.WithoutSchemaProperties(document);
        var schemas = document.GetProperty("components").GetProperty("schemas");
        var operations = new List<Operation>();
        foreach (var path in document.GetProperty("paths").EnumerateObject())
            foreach (var method in path.Value.EnumerateObject().Where(m => Methods.Contains(m.Name)))
            {
                var tag = method.Value.TryGetProperty("tags", out var tags) && tags.GetArrayLength() > 0 ? tags[0].GetString()! : "Other";
                operations.Add(new Operation(method.Name, path.Name, tag, method.Value));
            }
        // Sales are closed: the sales operations of the ContextIndex Cloud are not documented (SalesClosedDocs).
        operations.RemoveAll(o => SalesClosedDocs.HttpOperations.Contains(o.Key));
        var duplicate = operations.GroupBy(o => (o.Tag, o.Anchor)).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null) throw new InvalidOperationException("Two operations share the anchor " + duplicate.Key.Anchor);

        var groups = operations.GroupBy(o => o.Tag)
            .OrderBy(g => Array.IndexOf(TagOrder, g.Key) is var i and >= 0 ? i : int.MaxValue).ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        var pages = new List<Page> { IndexPage(groups, t) };
        foreach (var group in groups) pages.Add(TagPage(group.Key, [.. group], schemas, t));
        return pages;
    }

    public static string FileName(string tag) => Slug(tag) + ".mdx";

    // ------------------------------------------------------------------ index page

    private static Page IndexPage(List<IGrouping<string, Operation>> groups, Texts t)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"## {t["Groups"]} {{#groups}}\n\n");
        text.Append(CultureInfo.InvariantCulture, $"| {t["Group"]} | {t["Endpoints"]} | {t["Access"]} |\n|---|---|---|\n");
        foreach (var group in groups)
        {
            var access = group.Select(o => o.Access).Distinct().OrderBy(AccessRank).Select(a => AccessLabel(a, t));
            text.Append(CultureInfo.InvariantCulture,
                $"| [{Cell(t.Tag(group.Key))}](./reference/{Slug(group.Key)}) | {group.Count()} | {t.Join("{0}, {1}", access)} |\n");
        }
        text.Append('\n').Append(t.Format("{0} endpoints in {1} groups.", groups.Sum(g => g.Count()), groups.Count)).Append("\n\n");
        text.Append(CultureInfo.InvariantCulture, $"## {t["All endpoints"]} {{#all-endpoints}}\n\n");
        text.Append(CultureInfo.InvariantCulture, $"| {t["Endpoint"]} | {t["Summary"]} | {t["Group"]} | {t["Access"]} |\n|---|---|---|---|\n");
        foreach (var group in groups)
            foreach (var operation in group)
                text.Append(CultureInfo.InvariantCulture,
                    $"| [`{operation.Key}`](./reference/{Slug(group.Key)}#{operation.Anchor}) | {Cell(Summary(operation))} | {Cell(t.Tag(group.Key))} | {AccessLabel(operation.Access, t)} |\n");
        var head = $"""
            ---
            title: {Yaml(t["API reference"])}
            description: {Yaml(t["Every endpoint of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples."])}
            ---

            {t["The reference of every endpoint of the HTTP API under `/api/v1`."]}

            """;
        return new Page("index.mdx", "http-api/reference/index", head, text.ToString());
    }

    // ------------------------------------------------------------------ tag pages

    private static Page TagPage(string tag, List<Operation> operations, JsonElement schemas, Texts t)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"| {t["Endpoint"]} | {t["Summary"]} | {t["Access"]} |\n|---|---|---|\n");
        foreach (var operation in operations)
            text.Append(CultureInfo.InvariantCulture, $"| [`{operation.Key}`](#{operation.Anchor}) | {Cell(Summary(operation))} | {AccessLabel(operation.Access, t)} |\n");
        text.Append('\n');

        var used = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var operation in operations)
        {
            RenderOperation(text, operation, t);
            foreach (var part in new[] { "parameters", "requestBody", "responses" })
                if (operation.Element.TryGetProperty(part, out var element)) CollectSchemas(element, schemas, used);
        }
        used.Remove("ProblemDetails");
        if (used.Count > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"## {t["Schemas"]} {{#schemas}}\n\n");
            text.Append(t["The JSON objects of the requests and responses on this page. Property names are `camelCase`; properties whose value is `null` are left out of responses."]).Append("\n\n");
            foreach (var name in used) RenderSchema(text, name, schemas.GetProperty(name), t);
        }
        var display = t.Tag(tag);
        var head = $"""
            ---
            title: {Yaml(display)}
            description: {Yaml(t.Format("The {0} endpoints of the ContextIndex HTTP API with parameters, request and response bodies, status codes and curl examples.", display))}
            toc_max_heading_level: 2
            ---

            {t.Format("The endpoints of the group *{0}*. How to read this page: [API reference](../reference).", display)}

            """;
        return new Page(FileName(tag), "http-api/reference/" + Slug(tag), head, text.ToString());
    }

    private static void RenderOperation(StringBuilder text, Operation operation, Texts t)
    {
        var element = operation.Element;
        text.Append(CultureInfo.InvariantCulture, $"## `{operation.Key}` {{#{operation.Anchor}}}\n\n");
        text.Append(Prose(Summary(operation))).Append("\n\n");
        if (String(element, "description") is { Length: > 0 } description) text.Append(Prose(description)).Append("\n\n");

        var parameters = element.TryGetProperty("parameters", out var list) ? list.EnumerateArray().ToList() : [];
        var csrf = parameters.Any(p => String(p, "in") == "header" && String(p, "name") == "X-Requested-With");
        text.Append("| | |\n|---|---|\n");
        text.Append(CultureInfo.InvariantCulture, $"| {t["Access"]} | {AccessText(operation.Access, t)} |\n");
        text.Append(CultureInfo.InvariantCulture, $"| {t["Authentication"]} | {AuthenticationText(element, t)} |\n");
        if (csrf)
            text.Append(CultureInfo.InvariantCulture,
                $"| {t["CSRF header"]} | {t["`X-Requested-With: ContextIndex` with the browser session ([why](../authentication#the-csrf-header))"]} |\n");
        text.Append(CultureInfo.InvariantCulture, $"| {t["Rate limit"]} | {RateLimitText(element, t)} |\n\n");

        if (parameters.Count > 0)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"**{t["Parameters"]}**\n\n| {t["Name"]} | {t["In"]} | {t["Type"]} | {t["Required"]} | {t["Default"]} | {t["Description"]} |\n|---|---|---|---|---|---|\n");
            foreach (var parameter in parameters)
            {
                var schema = parameter.TryGetProperty("schema", out var s) ? s : default;
                var required = parameter.TryGetProperty("required", out var r) && r.GetBoolean();
                var rawDefault = schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("default", out var d) ? Raw(d) : null;
                var defaultValue = rawDefault is null ? "" : $"`{rawDefault}`";
                // The description repeats the default as a paragraph ("Default: `10`."); the Default column shows it already.
                var defaultParagraph = rawDefault is null ? null : t.Format("Default: `{0}`.", rawDefault);
                var parameterDescription = string.Join("\n\n", (String(parameter, "description") ?? "").ReplaceLineEndings("\n").Split("\n\n")
                    .Where(p => defaultParagraph is null || p.Trim() != defaultParagraph));
                var location = String(parameter, "in") ?? "";
                text.Append(CultureInfo.InvariantCulture,
                    $"| `{String(parameter, "name")}` | {(location is "path" or "query" or "header" or "cookie" ? t[location] : location)} | {TypeText(schema, t)} | {(required ? t["yes"] : t["no"])} | {Cell(defaultValue)} | {Cell(parameterDescription)} |\n");
            }
            text.Append('\n');
        }

        if (element.TryGetProperty("requestBody", out var body) && body.TryGetProperty("content", out var bodyContent))
        {
            var required = body.TryGetProperty("required", out var r) && r.GetBoolean();
            text.Append(CultureInfo.InvariantCulture, $"**{t["Request body"]}** ({(required ? t["required"] : t["optional"])})\n\n");
            text.Append(CultureInfo.InvariantCulture, $"| {t["Content type"]} | {t["Schema"]} |\n|---|---|\n");
            foreach (var media in bodyContent.EnumerateObject())
                text.Append(CultureInfo.InvariantCulture, $"| `{media.Name}` | {(media.Value.TryGetProperty("schema", out var schema) ? TypeText(schema, t) : "")} |\n");
            text.Append('\n');
            if (FirstBodyExample(bodyContent) is { } example)
            {
                text.Append(example.Summary is { Length: > 0 } summary ? t.Format("Example ({0}):", Prose(summary)) : t["Example:"]).Append("\n\n");
                text.Append("```json\n").Append(JsonSerializer.Serialize(example.Value, Indented).ReplaceLineEndings("\n")).Append("\n```\n\n");
            }
        }

        text.Append(CultureInfo.InvariantCulture, $"**{t["Responses"]}**\n\n| {t["Status"]} | {t["Meaning"]} | {t["Body"]} |\n|---|---|---|\n");
        foreach (var response in element.GetProperty("responses").EnumerateObject())
        {
            var bodies = response.Value.TryGetProperty("content", out var content)
                ? content.EnumerateObject().Select(m => m.Name == "application/problem+json"
                    ? t.Format("{0}: {1}", "`application/problem+json`", t["[problem details](../errors#the-format)"])
                    : m.Value.TryGetProperty("schema", out var schema) ? t.Format("{0}: {1}", $"`{m.Name}`", TypeText(schema, t)) : $"`{m.Name}`").ToList()
                : [];
            text.Append(CultureInfo.InvariantCulture,
                $"| `{response.Name}` | {Cell(String(response.Value, "description") ?? "")} | {(bodies.Count == 0 ? t["No body"] : string.Join("<br/>", bodies))} |\n");
        }
        text.Append('\n');

        text.Append(CultureInfo.InvariantCulture, $"**{t["Example"]}**\n\n```bash\n").Append(Curl(operation, parameters)).Append("\n```\n\n");
    }

    private static string Summary(Operation operation) => String(operation.Element, "summary") ?? "";

    // ------------------------------------------------------------------ access, authentication, rate limits

    private static int AccessRank(string access) => access switch { "public" => 0, "read" => 1, "session" => 2, "administrator" => 3, _ => 4 };

    private static string AccessLabel(string access, Texts t) => access switch
    {
        "public" => t["Public"],
        "read" => t["Read"],
        "session" => t["Session"],
        "administrator" => t["Administrator"],
        _ => throw new InvalidOperationException($"Unknown access '{access}': describe it in ApiReferenceGenerator."),
    };

    private static string AccessText(string access, Texts t) => access switch
    {
        "public" => t["Public: no credentials needed."],
        "read" => t["Read: any authenticated caller. Only projects the caller may read are visible; another project answers `404`."],
        "session" => t["Session: a signed-in user, or an API key with the `write` scope. Endpoints of a project also check the permission on that project ([who may call what](../authentication#who-may-call-what))."],
        "administrator" => t["Administrator: the administrator role (browser session, or an API key of an administrator with the `admin` scope)."],
        _ => throw new InvalidOperationException($"Unknown access '{access}': describe it in ApiReferenceGenerator."),
    };

    private static string AuthenticationText(JsonElement operation, Texts t)
    {
        var schemes = operation.TryGetProperty("security", out var security)
            ? security.EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).Distinct().ToList()
            : [];
        if (schemes.Count == 0) return t["None"];
        var texts = schemes.Select(s => s switch
        {
            "ApiKey" => t["API key in `X-Api-Key`"],
            "Bearer" => t["`Authorization: Bearer` with an API key (`cix_…`) or an OAuth access token (scope `contextindex.read`)"],
            "Cookie" => t["browser session (cookie `ContextIndex.Auth`)"],
            _ => throw new InvalidOperationException($"Unknown security scheme '{s}': describe it in ApiReferenceGenerator."),
        }).ToList();
        var result = t.Join("{0}; {1}", texts);
        if (schemes is ["Cookie"]) result = t.Format("{0} only: API keys and OAuth tokens get `403`", result);
        else if (operation.TryGetProperty("x-contextindex-api-key-scope", out var scope) && scope.GetString() is { Length: > 0 } needed)
            result = t.Join("{0}; {1}", [result, t.Format("API keys need the scope `{0}`; OAuth access tokens get `403`", needed)]);
        return t.Capitalize(result);
    }

    private static string RateLimitText(JsonElement operation, Texts t) =>
        !operation.TryGetProperty("x-contextindex-rate-limit", out var policy) ? t["No limit"]
        : policy.GetString() switch
        {
            "api" => t["[API](../versioning#rate-limits): per API key, else per user, else per client address"],
            "plugin-admin" => t["[Plugin administration](../versioning#rate-limits): per API key, else per user, else per client address"],
            var other => t.Format("Policy `{0}` ([rate limits](../versioning#rate-limits))", other ?? ""),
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

    private static void RenderSchema(StringBuilder text, string name, JsonElement schema, Texts t)
    {
        text.Append(CultureInfo.InvariantCulture, $"### `{name}` {{#{SchemaAnchor(name)}}}\n\n");
        if (String(schema, "description") is { Length: > 0 } description) text.Append(Prose(description)).Append("\n\n");
        if (schema.TryGetProperty("properties", out var properties) && properties.EnumerateObject().Any())
        {
            var required = schema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(e => e.GetString()).ToHashSet(StringComparer.Ordinal) : [];
            text.Append(CultureInfo.InvariantCulture, $"| {t["Property"]} | {t["Type"]} | {t["Required"]} | {t["Description"]} |\n|---|---|---|---|\n");
            foreach (var property in properties.EnumerateObject())
                text.Append(CultureInfo.InvariantCulture,
                    $"| `{property.Name}` | {TypeText(property.Value, t)} | {(required.Contains(property.Name) ? t["yes"] : t["no"])} | {Cell(PropertyDescription(property.Value, t))} |\n");
            text.Append('\n');
        }
        else
        {
            text.Append(t.Format("Type: {0}.", TypeText(schema, t, link: false))).Append("\n\n");
        }
    }

    private static string PropertyDescription(JsonElement schema, Texts t)
    {
        var parts = new List<string>();
        if (String(schema, "description") is { Length: > 0 } description) parts.Add(description);
        if (schema.TryGetProperty("default", out var d)) parts.Add(t.Format("Default: `{0}`.", Raw(d)));
        if (schema.TryGetProperty("minLength", out var minLength)) parts.Add(t.Format("At least {0} characters.", minLength.GetRawText()));
        if (schema.TryGetProperty("maxLength", out var maxLength)) parts.Add(t.Format("At most {0} characters.", maxLength.GetRawText()));
        if (schema.TryGetProperty("minimum", out var minimum)) parts.Add(t.Format("Minimum: {0}.", Raw(minimum)));
        if (schema.TryGetProperty("maximum", out var maximum)) parts.Add(t.Format("Maximum: {0}.", Raw(maximum)));
        if (String(schema, "pattern") is { } pattern && !IsNumberPattern(pattern)) parts.Add(t.Format("Pattern: `{0}`.", pattern));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// The type of a schema in words, with links to the schemas of the page: <c>integer (int32)</c>, <c>string, nullable</c>,
    /// <c>array of SearchResultItem</c>, <c>map of string to …</c>, <c>one of `a`, `b`</c>. Numbers that the server also reads
    /// from strings (<c>["integer", "string"]</c> with a number pattern) are shown as numbers.
    /// </summary>
    private static string TypeText(JsonElement schema, Texts t, bool link = true)
    {
        if (schema.ValueKind != JsonValueKind.Object) return t["any"];
        if (String(schema, "$ref") is { } reference)
        {
            var name = SchemaName(reference) ?? reference;
            if (name == "ProblemDetails") return t["[problem details](../errors#the-format)"];
            return link ? $"[`{name}`](#{SchemaAnchor(name)})" : $"`{name}`";
        }
        foreach (var combinator in new[] { "oneOf", "anyOf" })
        {
            if (!schema.TryGetProperty(combinator, out var variants)) continue;
            var nullable = variants.EnumerateArray().Any(v => String(v, "type") == "null");
            var others = t.Join("{0} or {1}", variants.EnumerateArray().Where(v => String(v, "type") != "null").Select(v => TypeText(v, t, link)));
            return nullable ? t.Format("{0}, nullable", others) : others;
        }
        if (schema.TryGetProperty("allOf", out var all)) return t.Join("{0} and {1}", all.EnumerateArray().Select(v => TypeText(v, t, link)));

        var types = Types(schema, out var isNullable);
        string text;
        if (schema.TryGetProperty("enum", out var values))
        {
            var listed = t.Join("{0}, {1}", values.EnumerateArray().Where(v => v.ValueKind != JsonValueKind.Null).Select(v => $"`{Raw(v)}`"));
            text = types.Count > 0 ? t.Format("{0}, one of {1}", t.Join("{0} or {1}", types.Select(n => t[n])), listed) : t.Format("one of {0}", listed);
            isNullable |= values.EnumerateArray().Any(v => v.ValueKind == JsonValueKind.Null);
        }
        else if (types.Count == 0)
        {
            text = t["any"];
        }
        else
        {
            text = t.Join("{0} or {1}", types.Select(type => type switch
            {
                "array" => ArrayText(schema, t, link),
                "object" when schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.Object =>
                    t.Format("map of string to {0}", TypeText(additional, t, link)),
                _ => (type is "string" or "integer" or "number" or "boolean" or "object" ? t[type] : type) + FormatSuffix(schema),
            }));
        }
        return isNullable ? t.Format("{0}, nullable", text) : text;
    }

    /// <summary>
    /// An array: of a plain type as one phrase of the language (<c>array of string</c>, which languages inflect: "Array von
    /// Zeichenfolgen"), of anything else as <c>array of {0}</c>.
    /// </summary>
    private static string ArrayText(JsonElement schema, Texts t, bool link)
    {
        if (!schema.TryGetProperty("items", out var items)) return t.Format("array of {0}", t["any"]);
        if (items.ValueKind == JsonValueKind.Object && !items.TryGetProperty("$ref", out _) && !items.TryGetProperty("enum", out _)
            && !items.TryGetProperty("oneOf", out _) && !items.TryGetProperty("anyOf", out _) && !items.TryGetProperty("allOf", out _)
            && !items.TryGetProperty("additionalProperties", out _)
            && Types(items, out var nullable) is [var type and ("string" or "integer" or "number" or "boolean" or "object")] && !nullable)
            return t["array of " + type] + FormatSuffix(items);
        return t.Format("array of {0}", TypeText(items, t, link));
    }

    private static List<string> Types(JsonElement schema, out bool isNullable)
    {
        var types = schema.TryGetProperty("type", out var type)
            ? type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(e => e.GetString()!).ToList() : [type.GetString()!]
            : [];
        isNullable = types.Remove("null");
        if (types.Contains("string") && (types.Contains("integer") || types.Contains("number")) && String(schema, "pattern") is { } pattern && IsNumberPattern(pattern))
            types.Remove("string");
        return types;
    }

    private static string FormatSuffix(JsonElement schema) => String(schema, "format") is { } format ? $" ({format})" : "";

    [GeneratedRegex(@"^\^-\?\(\?:0\|\[1-9\]")]
    private static partial Regex NumberPattern();

    private static bool IsNumberPattern(string pattern) => NumberPattern().IsMatch(pattern);

    // ------------------------------------------------------------------ text

    private static string? String(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Raw(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    /// <summary>A front matter value: as it is when YAML reads it as plain text, otherwise in double quotes.</summary>
    private static string Yaml(string value) =>
        value.Contains(": ", StringComparison.Ordinal) || value.Contains(" #", StringComparison.Ordinal) || value.Contains('"', StringComparison.Ordinal)
        || value.Length == 0 || "'&*!|>%@`{[-?:,".Contains(value[0], StringComparison.Ordinal) || value.EndsWith(':')
            ? JsonSerializer.Serialize(value, Compact)
            : value;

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
