// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace ContextIndex.Web;

/// <summary>
/// Translates the human-readable text of the OpenAPI document (introduction, tag names, operation summaries and descriptions,
/// parameter and schema descriptions, example summaries, response and security scheme descriptions) into a UI language for
/// the API reference at <c>/api/docs</c>, which requests <c>/openapi/v1.json?lang=&lt;code&gt;</c>. Without
/// <c>lang</c> (or with <c>lang=en</c> or an unsupported code) the document stays English, which keeps it stable for code
/// generators. Machine-relevant parts (paths, operation ids, tag names, schema names, enum values, parameter names, JSON
/// examples) are never changed: tags keep their names and get an <c>x-displayName</c>.
/// <para>
/// The English text stays in the code (endpoint summaries, <c>ApiParameterCatalog</c>, <c>ApiRequestExamples</c>,
/// <see cref="OpenApiDocumentation"/>, <see cref="OpenApiSecurity"/>). The translations are the <c>Resources/ApiDocs.&lt;code&gt;.resx</c>
/// files; their keys are derived from the English text (<see cref="KeyOf"/>: its first words plus a hash), and
/// <c>ApiDocs.resx</c> lists every English text under its key. Changing an English text therefore changes its key, and the
/// tests (<c>ApiDocsLocalizationTests</c>) name the texts that need a translation.
/// </para>
/// </summary>
public class ApiDocsLocalizer
{
    /// <summary>The query parameter of <c>/openapi/{documentName}.json</c> that selects the language.</summary>
    public const string LanguageParameter = "lang";

    /// <summary>The localizer used when the service provider registers none (tests register a recording subclass).</summary>
    public static ApiDocsLocalizer Shared { get; } = new();

    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.ApiDocs", typeof(ApiDocsLocalizer).Assembly);
    private static readonly ConcurrentDictionary<string, string> Keys = new(StringComparer.Ordinal);

    /// <summary>The localizer of the application (a registered one, otherwise <see cref="Shared"/>).</summary>
    public static ApiDocsLocalizer For(IServiceProvider services) => services.GetService<ApiDocsLocalizer>() ?? Shared;

    /// <summary>
    /// The language requested by the current document request (<c>?lang=de</c>), or null for English: no request, no or an
    /// unknown <c>lang</c>, or <c>lang=en</c>.
    /// </summary>
    public static CultureInfo? RequestedCulture(IServiceProvider services)
    {
        var context = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var language = UiLanguages.Find(context?.Request.Query[LanguageParameter].ToString());
        return language is null || language.Code == UiLanguages.DefaultCode ? null : CultureInfo.GetCultureInfo(language.Code);
    }

    /// <summary>
    /// The resource key of an English text: up to four of its first words and the first 32 bits of the SHA-256 of the text
    /// (line breaks normalized to <c>\n</c>), for example <c>Liveness_probe_5e2c0d1a</c>.
    /// </summary>
    public static string KeyOf(string english) => Keys.GetOrAdd(english, static text =>
    {
        var normalized = text.ReplaceLineEndings("\n");
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..8];
        var words = new List<string>(4);
        var word = new StringBuilder();
        foreach (var c in normalized)
        {
            if (char.IsAsciiLetterOrDigit(c)) word.Append(c);
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
                if (words.Count == 4) break;
            }
        }
        if (word.Length > 0 && words.Count < 4) words.Add(word.ToString());
        var prefix = string.Join('_', words);
        if (prefix.Length > 40) prefix = prefix[..40];
        return prefix.Length == 0 ? "T_" + hash : prefix + "_" + hash;
    });

    /// <summary>
    /// The text in the culture (null: English), or the English text when it has no translation. Line breaks are always
    /// <c>\n</c>, so the document is the same on every platform (raw string literals take the line endings of the checkout).
    /// </summary>
    public virtual string Translate(string english, CultureInfo? culture)
    {
        if (culture is not null && !string.IsNullOrWhiteSpace(english) && Resources.GetString(KeyOf(english), culture) is { Length: > 0 } translated)
            return translated.ReplaceLineEndings("\n");
        return english.Contains('\r', StringComparison.Ordinal) ? english.ReplaceLineEndings("\n") : english;
    }

    /// <summary>
    /// Translates the text the framework puts into the document (endpoint summaries and descriptions, tag names as
    /// <c>x-displayName</c>, response descriptions, schema descriptions). Parameters, examples, the introduction and the
    /// security schemes are translated where they are written.
    /// </summary>
    public void TranslateDocument(OpenApiDocument document, CultureInfo? culture)
    {
        var tagNames = new SortedSet<string>(StringComparer.Ordinal);
        var schemas = new HashSet<IOpenApiSchema>(ReferenceEqualityComparer.Instance);
        foreach (var operation in (document.Paths ?? []).Values.SelectMany(p => p.Operations ?? []).Select(o => o.Value))
        {
            if (operation.Summary is { } summary) operation.Summary = Translate(summary, culture);
            if (operation.Description is { } description) operation.Description = Translate(description, culture);
            foreach (var tag in operation.Tags ?? Enumerable.Empty<OpenApiTagReference>()) if (tag.Name is { } name) tagNames.Add(name);
            if (operation.RequestBody is OpenApiRequestBody body)
            {
                if (body.Description is { } bodyDescription) body.Description = Translate(bodyDescription, culture);
                foreach (var media in (body.Content ?? new Dictionary<string, IOpenApiMediaType>()).Values) Collect(media.Schema, schemas);
            }
            foreach (var response in (operation.Responses ?? []).Values.OfType<OpenApiResponse>())
            {
                if (response.Description is { } responseDescription) response.Description = Translate(responseDescription, culture);
                foreach (var media in (response.Content ?? new Dictionary<string, IOpenApiMediaType>()).Values) Collect(media.Schema, schemas);
            }
            foreach (var parameter in operation.Parameters ?? []) Collect(parameter.Schema, schemas);
        }
        foreach (var schema in (document.Components?.Schemas ?? new Dictionary<string, IOpenApiSchema>()).Values) Collect(schema, schemas);
        foreach (var schema in schemas.OfType<OpenApiSchema>())
            if (schema.Description is { } description) schema.Description = Translate(description, culture);

        // Tags: the name stays (operations refer to it); Scalar shows x-displayName.
        document.Tags ??= new HashSet<OpenApiTag>();
        foreach (var name in tagNames)
            if (!document.Tags.Any(t => t.Name == name)) document.Tags.Add(new OpenApiTag { Name = name });
        foreach (var tag in document.Tags)
        {
            if (tag.Name is { } name && Translate(name, culture) is var displayName && culture is not null)
            {
                tag.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                tag.Extensions["x-displayName"] = new JsonNodeExtension(JsonValue.Create(displayName));
            }
            if (tag.Description is { } tagDescription) tag.Description = Translate(tagDescription, culture);
        }
    }

    private static void Collect(IOpenApiSchema? schema, HashSet<IOpenApiSchema> seen)
    {
        if (schema is not OpenApiSchema concrete || !seen.Add(concrete)) return;
        foreach (var property in (concrete.Properties ?? new Dictionary<string, IOpenApiSchema>()).Values) Collect(property, seen);
        Collect(concrete.Items, seen);
        Collect(concrete.AdditionalProperties, seen);
        foreach (var part in (concrete.AllOf ?? []).Concat(concrete.OneOf ?? []).Concat(concrete.AnyOf ?? [])) Collect(part, seen);
    }
}
