// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Localization;
using Scalar.AspNetCore;

namespace ContextIndex.Web;

/// <summary>
/// Shows the API reference (<c>/api/docs</c>, Scalar) in the UI language of the request (culture cookie, docs/LOCALIZATION.md):
/// Scalar's own interface through its <c>localization</c> option, the content through the translated OpenAPI document
/// (<c>/openapi/v1.json?lang=&lt;code&gt;</c>, <see cref="ApiDocsLocalizer"/>). Scalar ships English, German, French, Spanish,
/// Portuguese and Arabic (right-to-left) itself; for Italian, Turkish and Greek every interface text comes from
/// <c>Resources/ScalarUi.&lt;code&gt;.resx</c> as <c>localization.translations</c> overrides (keys are Scalar's translation
/// paths, <c>ScalarUi.resx</c> lists the English texts of the bundled Scalar version). Texts a newer Scalar adds fall back
/// to English until they are translated.
/// </summary>
public static class ApiReferenceLocalization
{
    /// <summary>The UI languages Scalar translates itself (its built-in locales).</summary>
    public static IReadOnlySet<string> BuiltInLocales { get; } = new HashSet<string>(["en", "de", "fr", "es", "pt", "ar"], StringComparer.Ordinal);

    private static readonly ResourceManager Resources = new("ContextIndex.Web.Resources.ScalarUi", typeof(ApiReferenceLocalization).Assembly);
    private static readonly ConcurrentDictionary<string, JsonObject> Translations = new(StringComparer.Ordinal);

    /// <summary>The UI language of the request (its culture from the culture cookie; English without one).</summary>
    public static UiLanguage LanguageOf(HttpContext context) =>
        UiLanguages.For(context.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture ?? CultureInfo.CurrentUICulture);

    /// <summary>Points Scalar at the document in the request's language and selects its interface language and direction.</summary>
    public static void Apply(ScalarOptions options, HttpContext context, string openApiRoutePattern)
    {
        var language = LanguageOf(context);
        if (language.Code == UiLanguages.DefaultCode)
        {
            options.OpenApiRoutePattern = openApiRoutePattern;
            return;
        }
        options.OpenApiRoutePattern = $"{openApiRoutePattern}?{ApiDocsLocalizer.LanguageParameter}={language.Code}";
        options.Localization = new ScalarLocalizationOptions
        {
            Locale = language.Code,
            Direction = language.RightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight,
            Translations = BuiltInLocales.Contains(language.Code) ? null : TranslationsFor(language.Code).DeepClone().AsObject(),
        };
    }

    /// <summary>
    /// The interface translations of a language Scalar does not ship, nested by the dotted resource keys
    /// (<c>apiClient.requestBlock.send</c> → <c>{"apiClient":{"requestBlock":{"send":…}}}</c>); empty for other languages.
    /// </summary>
    public static JsonObject TranslationsFor(string code) => Translations.GetOrAdd(code, static code =>
    {
        var root = new JsonObject();
        if (Resources.GetResourceSet(CultureInfo.GetCultureInfo(code), createIfNotExists: true, tryParents: false) is not { } set) return root;
        foreach (var entry in set.Cast<DictionaryEntry>().OrderBy(e => (string)e.Key, StringComparer.Ordinal))
        {
            if (entry.Value is not string text) continue;
            var path = ((string)entry.Key).Split('.');
            var node = root;
            foreach (var segment in path[..^1])
            {
                if (node[segment] is not JsonObject child) node[segment] = child = new JsonObject();
                node = child;
            }
            node[path[^1]] = text;
        }
        return root;
    });
}
