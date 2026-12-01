// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Xml.Linq;
using ContextIndex.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.OpenApi;

/// <summary>Records every English text the OpenAPI transformers ask for (the document requested without a language).</summary>
internal sealed class RecordingApiDocsLocalizer : ApiDocsLocalizer
{
    public ConcurrentDictionary<string, byte> English { get; } = new(StringComparer.Ordinal);

    public override string Translate(string english, CultureInfo? culture)
    {
        if (culture is null && !string.IsNullOrWhiteSpace(english)) English.TryAdd(english.ReplaceLineEndings("\n"), 0);
        return base.Translate(english, culture);
    }
}

public sealed class LocalizedOpenApiFixture : OpenApiTestFactory, IAsyncLifetime
{
    internal RecordingApiDocsLocalizer Recorder { get; } = new();
    public JsonElement English { get; private set; }
    public IReadOnlyDictionary<string, JsonElement> Localized { get; private set; } = new Dictionary<string, JsonElement>();
    public HttpClient Client { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<ApiDocsLocalizer>(Recorder));
    }

    public async ValueTask InitializeAsync()
    {
        var adminId = await EnsureInitializedAsync();
        Client = CreateClient();
        Client.DefaultRequestHeaders.Add("X-Api-Key", await CreateApiKeyAsync(adminId));
        English = await GetAsync("/openapi/v1.json");
        var localized = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var language in UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode))
            localized[language.Code] = await GetAsync("/openapi/v1.json?lang=" + language.Code);
        Localized = localized;
    }

    public async Task<JsonElement> GetAsync(string url, Action<HttpRequestMessage>? configure = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        configure?.Invoke(request);
        using var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {body}");
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }
}

/// <summary>
/// The OpenAPI document of the API reference is translated per <c>?lang=</c>: summaries, descriptions and example names in the
/// UI language, while paths, operation ids, tags, parameter and schema names, enum values and JSON examples stay identical, and
/// the plain document stays English.
/// </summary>
public sealed class ApiDocsLocalizationTests(LocalizedOpenApiFixture fixture) : IClassFixture<LocalizedOpenApiFixture>
{
    private static readonly string[] Methods = ["get", "put", "post", "delete", "patch"];

    private static string ResourcesDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "src", "ContextIndex.Web", "Resources");
    }

    private static Dictionary<string, string> Resources(string code) =>
        XDocument.Load(Path.Combine(ResourcesDirectory(), code == UiLanguages.DefaultCode ? "ApiDocs.resx" : $"ApiDocs.{code}.resx"))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => ((string?)e.Element("value") ?? "").ReplaceLineEndings("\n"), StringComparer.Ordinal);

    private static IEnumerable<(string Key, JsonElement Operation)> Operations(JsonElement document) =>
        document.GetProperty("paths").EnumerateObject().SelectMany(path => path.Value.EnumerateObject()
            .Where(m => Methods.Contains(m.Name)).Select(m => ($"{m.Name.ToUpperInvariant()} {path.Name}", m.Value)));

    private static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [Fact]
    public void Every_english_text_of_the_document_is_listed_in_the_neutral_resources()
    {
        var english = Resources(UiLanguages.DefaultCode);
        Assert.True(fixture.Recorder.English.Count > 400, $"only {fixture.Recorder.English.Count} texts were translated");
        // The fixed texts of the reference pages of the documentation site (ApiReferenceGenerator) are translated in the same resources.
        var texts = fixture.Recorder.English.Keys.Concat(ApiReferenceGenerator.FixedTexts).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var missing = texts.Where(t => !english.TryGetValue(ApiDocsLocalizer.KeyOf(t), out var value) || value != t).ToList();
        Assert.True(missing.Count == 0, "Add to ApiDocs.resx (English only: the ApiDocs.<code>.resx files get the translation in the pre-public translation pass):\n" + string.Join("\n",
            missing.Select(t => new XElement("data", new XAttribute("name", ApiDocsLocalizer.KeyOf(t)), new XAttribute(XNamespace.Xml + "space", "preserve"),
                new XElement("value", t)).ToString(SaveOptions.DisableFormatting))));
        // No leftovers: every resource is still used by the document or the reference pages.
        var used = texts.Select(ApiDocsLocalizer.KeyOf).ToHashSet(StringComparer.Ordinal);
        var unused = english.Keys.Where(k => !used.Contains(k)).Order(StringComparer.Ordinal).ToList();
        Assert.True(unused.Count == 0, "Unused in ApiDocs.resx (remove from every language): " + string.Join(", ", unused));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("ar")]
    public void Translated_documents_keep_every_machine_relevant_part(string code)
    {
        var localized = fixture.Localized[code];
        var english = fixture.English;
        Assert.Equal(english.GetProperty("openapi").GetString(), localized.GetProperty("openapi").GetString());
        Assert.Equal(english.GetProperty("paths").EnumerateObject().Select(p => p.Name), localized.GetProperty("paths").EnumerateObject().Select(p => p.Name));
        var englishOperations = Operations(english).ToDictionary(o => o.Key, o => o.Operation, StringComparer.Ordinal);
        var localizedOperations = Operations(localized).ToDictionary(o => o.Key, o => o.Operation, StringComparer.Ordinal);
        Assert.Equal(englishOperations.Keys.Order(StringComparer.Ordinal), localizedOperations.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, operation) in englishOperations)
        {
            var translated = localizedOperations[key];
            Assert.Equal(Text(operation, "operationId"), Text(translated, "operationId"));
            Assert.Equal(Tags(operation), Tags(translated));
            Assert.Equal(Parameters(operation), Parameters(translated));
            Assert.Equal(Machine(operation, "requestBody"), Machine(translated, "requestBody"));
            Assert.Equal(Machine(operation, "responses"), Machine(translated, "responses"));
            Assert.Equal(Machine(operation, "security"), Machine(translated, "security"));
        }
        Assert.Equal(Machine(english.GetProperty("components"), "schemas"), Machine(localized.GetProperty("components"), "schemas"));
        Assert.Equal(Machine(english.GetProperty("components"), "securitySchemes"), Machine(localized.GetProperty("components"), "securitySchemes"));
        Assert.Equal(Machine(english.GetProperty("components"), "examples"), Machine(localized.GetProperty("components"), "examples"));

        static string Tags(JsonElement operation) => operation.TryGetProperty("tags", out var tags) ? tags.GetRawText() : "";

        static string Parameters(JsonElement operation) => operation.TryGetProperty("parameters", out var parameters)
            ? string.Join("|", parameters.EnumerateArray().Select(p => $"{Text(p, "name")}:{Text(p, "in")}:{Machine(p, "schema")}:{Machine(p, "example")}:{Machine(p, "examples")}"))
            : "";
    }

    /// <summary>The JSON without its human-readable text (descriptions, summaries, display names), as compact text.</summary>
    private static string Machine(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return "";
        return JsonSerializer.Serialize(Strip(value));

        static object? Strip(JsonElement node) => node.ValueKind switch
        {
            JsonValueKind.Object => node.EnumerateObject().Where(p => p.Name is not ("description" or "summary" or "x-displayName"))
                .ToDictionary(p => p.Name, p => Strip(p.Value), StringComparer.Ordinal),
            JsonValueKind.Array => node.EnumerateArray().Select(Strip).ToList(),
            _ => node.Clone(),
        };
    }

    [Theory]
    [InlineData("de")]
    [InlineData("ar")]
    public void Translated_documents_show_summaries_descriptions_and_tags_in_the_language(string code)
    {
        var resources = Resources(code);
        // A text without a translation is pending: the document shows the English text (ApiDocsLocalizer falls back per text).
        var pending = new SortedSet<string>(StringComparer.Ordinal);
        bool IsPending(string english) => !resources.ContainsKey(ApiDocsLocalizer.KeyOf(english.ReplaceLineEndings("\n")));
        string Expected(string english)
        {
            var normalized = english.ReplaceLineEndings("\n");
            if (resources.TryGetValue(ApiDocsLocalizer.KeyOf(normalized), out var text)) return text;
            pending.Add(ApiDocsLocalizer.KeyOf(normalized));
            return normalized;
        }
        var localized = Operations(fixture.Localized[code]).ToDictionary(o => o.Key, o => o.Operation, StringComparer.Ordinal);
        var differing = 0;
        foreach (var (key, operation) in Operations(fixture.English))
        {
            var english = Text(operation, "summary")!;
            var translated = Text(localized[key], "summary");
            Assert.Equal(Expected(english), translated);
            // A pending summary is English on purpose (reported below), not a translation that kept the English text.
            if (translated != english || IsPending(english)) differing++;
            if (Text(operation, "description") is { } description) Assert.Equal(Expected(description), Text(localized[key], "description"));
        }
        Assert.True(differing > localized.Count * 9 / 10, $"only {differing} of {localized.Count} summaries are translated");
        PendingTranslations.Report($"{code}: ApiDocs texts of the document", pending);

        var search = localized["GET /api/v1/search"];
        var searchSummary = Text(Operations(fixture.English).Single(o => o.Key == "GET /api/v1/search").Operation, "summary")!;
        if (!IsPending(searchSummary)) Assert.NotEqual(searchSummary, Text(search, "summary"));
        var mode = search.GetProperty("parameters").EnumerateArray().Single(p => Text(p, "name") == "mode");
        var modeDescription = Text(mode, "description")!;
        Assert.StartsWith(Expected("How results are found."), modeDescription, StringComparison.Ordinal);
        Assert.Contains(Expected("Allowed values:"), modeDescription, StringComparison.Ordinal);
        Assert.Contains("- `hybrid`: ", modeDescription, StringComparison.Ordinal);
        Assert.Contains("`hybrid`", modeDescription, StringComparison.Ordinal);
        Assert.Equal(["hybrid", "keyword", "semantic"], mode.GetProperty("schema").GetProperty("enum").EnumerateArray().Select(v => v.GetString()));

        var document = fixture.Localized[code];
        Assert.Equal(Expected(OpenApiDocumentation.Introduction), Text(document.GetProperty("info"), "description"));
        Assert.Equal("ContextIndex API", Text(document.GetProperty("info"), "title"));
        var tags = document.GetProperty("tags").EnumerateArray().ToDictionary(t => Text(t, "name")!, t => Text(t, "x-displayName"), StringComparer.Ordinal);
        Assert.Equal(Expected("Knowledge"), tags["Knowledge"]);
        Assert.Equal(Expected("Project management"), tags["Project management"]);
        var bearer = document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        var bearerDescription = Text(fixture.English.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer"), "description")!;
        if (!IsPending(bearerDescription)) Assert.NotEqual(bearerDescription, Text(bearer, "description"));
    }

    [Fact]
    public async Task The_plain_document_stays_english_whatever_the_browser_language()
    {
        var plain = fixture.English.GetRawText();
        Assert.DoesNotContain("x-displayName", plain, StringComparison.Ordinal);
        Assert.Equal("Liveness probe.", Text(Operations(fixture.English).Single(o => o.Key == "GET /api/v1/health").Operation, "summary"));
        foreach (var url in new[] { "/openapi/v1.json?lang=en", "/openapi/v1.json?lang=xx", "/openapi/v1.json?lang=" })
            Assert.Equal(plain, (await fixture.GetAsync(url)).GetRawText());
        // Neither the culture cookie of the UI nor Accept-Language changes the plain document (code generators get a stable document).
        Assert.Equal(plain, (await fixture.GetAsync("/openapi/v1.json", r => r.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("de")))).GetRawText());
        Assert.Equal(plain, (await fixture.GetAsync("/openapi/v1.json", r => r.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Dar%7Cuic%3Dar"))).GetRawText());
        // A translated document does not leak into later plain requests.
        await fixture.GetAsync("/openapi/v1.json?lang=tr");
        Assert.Equal(plain, (await fixture.GetAsync("/openapi/v1.json")).GetRawText());
    }

    [Fact]
    public void Every_language_gets_its_own_document()
    {
        foreach (var language in UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode))
        {
            var resources = Resources(language.Code);
            var summary = Text(Operations(fixture.Localized[language.Code]).Single(o => o.Key == "GET /api/v1/search").Operation, "summary");
            var english = Text(Operations(fixture.English).Single(o => o.Key == "GET /api/v1/search").Operation, "summary")!;
            // A pending translation shows the English text.
            Assert.Equal(resources.GetValueOrDefault(ApiDocsLocalizer.KeyOf(english), english), summary);
        }
    }
}
